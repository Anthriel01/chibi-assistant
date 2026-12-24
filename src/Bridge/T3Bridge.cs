using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Chibi
{
    /// <summary>
    /// Talks to T3 Code through the installed "t3 thread" command. See docs/T3.md.
    /// SendAsync gives a real agent a real task: call it only after the user confirmed target and text.
    /// </summary>
    internal sealed class T3Bridge
    {
        public const int MaxMessageLength = 120000;
        private const int MaxThreads = 50;
        private const string CheckFirst =
            " Mesaj T3'e ulaşmış olabilir; tekrar göndermeden önce T3 Code'da sohbeti kontrol edin.";

        // Also keeps cmd.exe metacharacters and leading dashes off the command line.
        private static readonly Regex ThreadId = new Regex(@"\A[A-Za-z0-9][A-Za-z0-9_:-]{0,199}\z");
        private static readonly TimeSpan ListTimeout = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan StatusInterval = TimeSpan.FromSeconds(5);

        internal const string StartArguments =
            "thread start --json --provider claudeAgent --model claude-sonnet-5-6 --option effort=high . -";
        private readonly Func<bool> openDesktop;
        private readonly string cliPath;
        private int sending;

        /// <summary>
        /// Folders inside the T3 projects whose threads ListAsync returns; the CLI cannot list projects.
        /// Defaults to T3's scratch project. Set before calling ListAsync.
        /// </summary>
        public List<string> ProjectFolders { get; private set; }

        public T3Bridge()
            : this(null, T3Desktop.OpenIfNeeded)
        {
        }

        /// <param name="cliPath">Full path of the t3 launcher, or null to find the installed one.</param>
        public T3Bridge(string cliPath) : this(cliPath, () => false) { }

        internal T3Bridge(string cliPath, Func<bool> openDesktop)
        {
            this.openDesktop = openDesktop;
            this.cliPath = cliPath;
            string home = Environment.GetEnvironmentVariable("T3CODE_HOME");
            if (string.IsNullOrWhiteSpace(home))
                home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".t3");
            ProjectFolders = new List<string> { Path.Combine(home, "scratch") };
        }

        // Only a read-only probe may be repeated. Never retry a start/send after handoff.
        public Task StartAsync(string folder, string message, CancellationToken cancel)
        {
            return Task.Run(() => DeliverAsync(null, folder, message, cancel), cancel);
        }

        public Task QueueAsync(string threadId, string message, CancellationToken cancel)
        {
            if (!ThreadId.IsMatch(threadId ?? "")) throw new T3BridgeException("T3 sohbetini seç.", false);
            return Task.Run(() => DeliverAsync(threadId, null, message, cancel), cancel);
        }

        private async Task DeliverAsync(string id, string folder, string message, CancellationToken cancel)
        {
            if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength)
                throw new T3BridgeException("Mesaj uzunluğunu kontrol et.", false);
            if (Interlocked.CompareExchange(ref sending, 1, 0) != 0)
                throw new T3BridgeException("Bir mesaj zaten gönderiliyor.", false);
            try
            {
                cancel.ThrowIfCancellationRequested();
                bool opening = openDesktop();
                if (opening) await WaitUntilReady(folder ?? ProjectFolders[0], cancel).ConfigureAwait(false);
                string cli = RequireCli();
                if (id == null && !IsLocalFolder(folder))
                    throw new T3BridgeException("T3 proje klasörü bulunamadı. Taslak gönderilmedi.", false);
                string args = id == null ? StartArguments : "thread send --json " + id + " -";
                var result = await T3Cli.RunAsync(cli, args, message, folder ?? Path.GetDirectoryName(cli),
                    TimeSpan.FromSeconds(30), cancel).ConfigureAwait(false);
                if (result.ExitCode != 0) throw Failure(result, true);
                if (id == null)
                {
                    var receipt = Parse(result.Output) as IDictionary<string, object>;
                    if (receipt == null || !ThreadId.IsMatch(Text(receipt, "threadId"))) throw Unexpected(true);
                }
            }
            finally { Interlocked.Exchange(ref sending, 0); }
        }

        private async Task WaitUntilReady(string folder, CancellationToken cancel)
        {
            var elapsed = Stopwatch.StartNew();
            var timeout = TimeSpan.FromSeconds(45);
            while (elapsed.Elapsed < timeout)
            {
                cancel.ThrowIfCancellationRequested();
                string cli = cliPath ?? T3Cli.Find();
                if (cli != null && File.Exists(cli) && IsLocalFolder(folder))
                {
                    try
                    {
                        var probe = await T3Cli.RunAsync(cli, "thread list --json", null, folder,
                            TimeSpan.FromSeconds(5), cancel).ConfigureAwait(false);
                        if (probe.ExitCode == 0) return;
                        if (!Has(probe.Error, "No running T3 Code server") &&
                            !Has(probe.Error, "Could not reach the T3 Code server")) throw Failure(probe, false);
                    }
                    catch (TimeoutException) { } // The server may still be starting.
                }
                await Task.Delay(650, cancel).ConfigureAwait(false);
            }
            throw new T3BridgeException("T3 Code hazır olmadı. Taslak gönderilmedi.", false);
        }

        /// <summary>
        /// Sends one message and returns the agent's final answer. It is sent at most once and never retried.
        /// Throws T3BridgeException (Turkish message) or OperationCanceledException. Cancelling stops the
        /// waiting only: an agent that already has the message keeps working in T3 Code.
        /// status runs on the caller's SynchronizationContext when there is one.
        /// </summary>
        public Task<string> SendAsync(string threadId, string message, Action<string> status, CancellationToken cancel)
        {
            Action<string> report = OnCallerContext(status);
            return Task.Run(() => SendCoreAsync(threadId, message, report, cancel), cancel);
        }

        /// <summary>Thread id -> title, most recently updated first, at most 50. Read-only.</summary>
        public Task<Dictionary<string, string>> ListAsync(CancellationToken cancel)
        {
            string[] folders = ProjectFolders.ToArray();
            return Task.Run(() => ListCoreAsync(folders, cancel), cancel);
        }

        private async Task<string> SendCoreAsync(string threadId, string message, Action<string> report, CancellationToken cancel)
        {
            string id = (threadId ?? "").Trim();
            if (!ThreadId.IsMatch(id))
                throw new T3BridgeException("Geçerli bir T3 sohbeti seçilmedi.", false);
            if (string.IsNullOrWhiteSpace(message))
                throw new T3BridgeException("Mesaj boş.", false);
            if (message.Length > MaxMessageLength)
                throw new T3BridgeException("Mesaj çok uzun (en fazla " + MaxMessageLength + " karakter).", false);
            if (Interlocked.CompareExchange(ref sending, 1, 0) != 0)
                throw new T3BridgeException("Önceki mesajın yanıtı hâlâ bekleniyor.", false);

            try
            {
                string cli = RequireCli();
                report("T3 Code'a iletiliyor…");
                Task<T3CliResult> run = T3Cli.RunAsync(cli, "thread send --wait --json " + id + " -", message,
                    Path.GetDirectoryName(cli), Timeout.InfiniteTimeSpan, cancel);

                DateTime started = DateTime.UtcNow;
                while (await Task.WhenAny(run, Task.Delay(StatusInterval)).ConfigureAwait(false) != run)
                    report("Yanıt bekleniyor… (" + (int)(DateTime.UtcNow - started).TotalSeconds + " sn)");

                string reply = ReadReply(await run.ConfigureAwait(false));
                report("Yanıt geldi.");
                return reply;
            }
            finally
            {
                Interlocked.Exchange(ref sending, 0);
            }
        }

        private async Task<Dictionary<string, string>> ListCoreAsync(string[] folders, CancellationToken cancel)
        {
            string cli = RequireCli();
            var threads = new List<IDictionary<string, object>>();
            bool anyProject = false;

            foreach (string folder in folders.Where(IsLocalFolder).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                T3CliResult result;
                try
                {
                    // --project defaults to the working folder, which keeps the path off the command line.
                    result = await T3Cli.RunAsync(cli, "thread list --json", null, folder, ListTimeout, cancel).ConfigureAwait(false);
                }
                catch (TimeoutException error)
                {
                    throw new T3BridgeException("T3 Code sohbet listesini zamanında vermedi. Tekrar deneyin.", false, error);
                }

                if (result.ExitCode != 0)
                {
                    if (Has(result.Error, "No T3 Code project matches")) continue;
                    throw Failure(result, false);
                }
                var items = Parse(result.Output) as IEnumerable;
                if (items == null || items is IDictionary) throw Unexpected(false);
                anyProject = true;
                threads.AddRange(items.OfType<IDictionary<string, object>>());
            }

            if (!anyProject)
                throw new T3BridgeException("Seçili klasörlerde bir T3 projesi bulunamadı. Ayarlardan bir T3 proje klasörü ekleyin.", false);

            var titles = new Dictionary<string, string>();
            foreach (IDictionary<string, object> thread in threads.OrderByDescending(t => Text(t, "updatedAt"), StringComparer.Ordinal))
            {
                string id = Text(thread, "threadId");
                if (!ThreadId.IsMatch(id) || titles.ContainsKey(id)) continue;
                string title = OneLine(Text(thread, "title"), 200);
                titles.Add(id, title.Length == 0 ? "(başlıksız)" : title);
                if (titles.Count == MaxThreads) break;
            }
            return titles;
        }

        private string RequireCli()
        {
            string cli = cliPath ?? T3Cli.Find();
            if (cli == null || !File.Exists(cli))
                throw new T3BridgeException("t3 komutu bulunamadı. T3 Code'u kurup bir kez açın, sonra tekrar deneyin.", false);
            return cli;
        }

        /// <summary>Reads the { status, reply, error } object that "send --wait --json" prints.</summary>
        internal static string ReadReply(T3CliResult result)
        {
            var run = Parse(result.Output) as IDictionary<string, object>;
            string state = run == null ? "" : Text(run, "status");
            if (state.Length == 0)
            {
                if (result.ExitCode == 0) throw Unexpected(true);
                throw Failure(result, true);
            }

            switch (state)
            {
                case "completed":
                    string reply = Text(run, "reply");
                    if (string.IsNullOrWhiteSpace(reply))
                        throw new T3BridgeException("Ajan işi bitirdi ama yazılı yanıt bırakmadı. Ayrıntı için T3 Code'da sohbeti açın.", true);
                    return reply;
                case "waiting":
                    throw new T3BridgeException("Ajan sizden onay veya yanıt bekliyor. Devam etmek için T3 Code'da sohbeti açın.", true);
                case "cancelled":
                case "interrupted":
                case "rolled_back":
                    throw new T3BridgeException("Ajanın çalışması T3 Code'da durduruldu.", true);
                default:
                    string detail = OneLine(Text(run, "error"), 300);
                    throw new T3BridgeException("Ajan işi tamamlayamadı" + (detail.Length == 0 ? "." : ": " + detail)
                        + " Ayrıntı için T3 Code'da sohbeti açın.", true);
            }
        }

        private static T3BridgeException Failure(T3CliResult result, bool sending)
        {
            string error = result.Error ?? "";
            // These are raised before the message is handed over.
            if (Has(error, "No T3 Code project matches"))
                return new T3BridgeException("Klasör T3 Code’da kayıtlı değil. Başka bir proje seç.", false);
            if (Has(error, "No running T3 Code server"))
                return new T3BridgeException("T3 Code çalışmıyor. Uygulamayı açıp tekrar deneyin.", false);
            if (Has(error, "T3 Code has moved or been removed"))
                return new T3BridgeException("T3 Code taşınmış veya kaldırılmış. Uygulamayı bir kez açıp tekrar deneyin.", false);
            if (Has(error, "Update T3 Code") || Has(error, "Update the t3 CLI"))
                return new T3BridgeException("T3 Code sürümü uyumsuz. T3 Code'u güncelleyin." + (sending ? CheckFirst : ""), sending);
            if (Has(error, "is no longer available"))
                return new T3BridgeException("Bu T3 sohbeti artık yok. Listeyi yenileyip başka bir sohbet seçin." + (sending ? CheckFirst : ""), sending);
            if (Has(error, "Could not reach the T3 Code server"))
                return new T3BridgeException("T3 Code ile bağlantı kurulamadı veya koptu." + (sending ? CheckFirst : ""), sending);

            string detail = OneLine(error, 300);
            return new T3BridgeException("T3 komutu başarısız oldu (kod " + result.ExitCode + ")"
                + (detail.Length == 0 ? "." : ": " + detail) + (sending ? CheckFirst : ""), sending);
        }

        private static T3BridgeException Unexpected(bool sending)
        {
            return new T3BridgeException("T3 Code beklenmeyen bir yanıt verdi. T3 Code'u güncelleyin."
                + (sending ? CheckFirst : ""), sending);
        }

        private static object Parse(string json)
        {
            try
            {
                var serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                return serializer.DeserializeObject(json ?? "");
            }
            catch (ArgumentException)
            {
                return null;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        private static string Text(IDictionary<string, object> item, string key)
        {
            object value;
            return item.TryGetValue(key, out value) ? value as string ?? "" : "";
        }

        private static bool Has(string text, string part)
        {
            return text != null && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string OneLine(string text, int limit)
        {
            text = Regex.Replace(text ?? "", @"\x1B\[[0-?]*[ -/]*[@-~]", "");
            text = Regex.Replace(text, @"[\s\p{Cc}]+", " ").Trim();
            if (text.Length <= limit) return text;
            int end = char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit;
            return text.Substring(0, end) + "…";
        }

        private static bool IsLocalFolder(string folder)
        {
            // cmd.exe cannot start in a UNC folder and would silently use another one.
            return !string.IsNullOrWhiteSpace(folder) && !folder.StartsWith(@"\\", StringComparison.Ordinal)
                && Directory.Exists(folder) && Path.IsPathRooted(folder);
        }

        private static Action<string> OnCallerContext(Action<string> status)
        {
            if (status == null) return delegate { };
            SynchronizationContext context = SynchronizationContext.Current;
            Action<string> safe = delegate(string text)
            {
                // A closed window must not cost the user the agent's answer.
                try { status(text); }
                catch (Exception) { }
            };
            if (context == null) return safe;
            return delegate(string text)
            {
                try { context.Post(delegate { safe(text); }, null); }
                catch (InvalidOperationException) { } // The UI thread is gone.
            };
        }
    }
}
