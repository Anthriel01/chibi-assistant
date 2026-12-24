using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Chibi
{
    /// <summary>
    /// Console tests for the T3 bridge. This exe also plays a fake t3: the thread id or folder name picks
    /// the scenario, so nothing reaches T3 Code. "--smoke" runs read-only checks on the installed t3.
    /// </summary>
    internal static class BridgeTests
    {
        private const string Message = "Şğıİ 😀 \"tırnak\" %PATH% & calc | ^ !x!\r\n-ikinci satır";
        private static int failures;
        private static string root;
        private static T3Bridge bridge;

        private static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "thread") return FakeT3(args);
            if (args.Length > 0 && args[0] == "--smoke") return Smoke();

            root = Path.Combine(Path.GetTempPath(), "chibi köprü & test " + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                File.Copy(typeof(BridgeTests).Assembly.Location, Path.Combine(root, "fake.exe"));
                string cli = Path.Combine(root, "t3.cmd");
                File.WriteAllText(cli, "@echo off\r\n\"%~dp0fake.exe\" %*\r\nexit /b %ERRORLEVEL%\r\n", Encoding.ASCII);
                bridge = new T3Bridge(cli);

                Check("message survives stdin unchanged", Send("echo", Message) == Message);
                bridge.QueueAsync("queue",Message,CancellationToken.None).GetAwaiter().GetResult();
                Check("background queue without --wait",true);
                string big = new string('ş', T3Bridge.MaxMessageLength);
                Check("largest message", Send("echo", big) == big);
                Fails("needs input", "waiting", "onay veya yanıt", true);
                Fails("failed run", "failed", "kota doldu", true);
                Fails("interrupted run", "interrupted", "durduruldu", true);
                Fails("no reply text", "silent", "yazılı yanıt bırakmadı", true);
                Fails("garbage output", "garbage", "beklenmeyen", true);
                Fails("server not running", "down", "T3 Code çalışmıyor", false);
                Fails("connection lost", "lost", "kontrol edin", true);
                Fails("missing thread", "gone", "artık yok", true);
                Fails("unknown failure", "odd", "kod 7", true);
                foreach (string id in new[] { null, "", "--help", "a&calc", "a b", "a%b", "a\"b", "a\nb" })
                    Fails("rejected id", id, "sohbeti seçilmedi", false);
                Check("empty message", Error(() => Send("echo", " \r\n")).Message == "Mesaj boş.");
                Check("long message", Error(() => Send("echo", big + "x")).Message.Contains("çok uzun"));
                Check("missing cli", Error(() => new T3Bridge(Path.Combine(root, "none.cmd"))
                    .SendAsync("echo", "x", null, CancellationToken.None).GetAwaiter().GetResult()).Message.Contains("bulunamadı"));
                NewThreadTest(cli);
                CancelTest();
                StatusTest();
                ListTest();
            }
            finally
            {
                try { Directory.Delete(root, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            return failures == 0 ? 0 : 1;
        }

        private static void NewThreadTest(string cli)
        {
            string project = Directory.CreateDirectory(Path.Combine(root, "new & özel")).FullName;
            int opens = 0;
            var desktop = new T3Bridge(cli, () => ++opens == 1);
            Action send = () => desktop.StartAsync(project, Message, CancellationToken.None).GetAwaiter().GetResult();
            string probes = Path.Combine(project, "probes"), starts = Path.Combine(project, "starts");
            send();
            Check("cold launch waits for the server before handing off once",
                opens == 1 && File.ReadAllText(probes) == "pp" && File.ReadAllText(starts) == "s");
            send();
            Check("second draft starts another Sonnet 5.6 High thread without a warm probe",
                opens == 2 && File.ReadAllText(probes) == "pp" && File.ReadAllText(starts) == "ss");
            File.WriteAllText(Path.Combine(project, "lost"), "");
            var lost = Error(send) as T3BridgeException;
            Check("no retry after lost launch receipt", lost != null && lost.MayHaveBeenDelivered
                && File.ReadAllText(starts) == "sss");
            File.WriteAllText(Path.Combine(project, "invalid"), "");
            var invalid = Error(send) as T3BridgeException;
            Check("missing thread id is uncertain", invalid != null && invalid.MayHaveBeenDelivered
                && File.ReadAllText(starts) == "ssss");
            var cancelled = new T3Bridge(cli, () => true);
            using (var token = new CancellationTokenSource())
            {
                File.Delete(probes);
                var pending = cancelled.StartAsync(project, Message, token.Token);
                Check("first readiness check", SpinWait.SpinUntil(() => File.Exists(probes), 5000));
                token.Cancel();
                Check("cancelling startup never sends", Error(() => pending.GetAwaiter().GetResult())
                    is OperationCanceledException && File.ReadAllText(starts) == "ssss");
            }
            var missing = Error(() => desktop.StartAsync(Path.Combine(root, "missing"), Message,
                CancellationToken.None).GetAwaiter().GetResult()) as T3BridgeException;
            Check("missing project cannot silently fall back", missing != null && !missing.MayHaveBeenDelivered);
            Check("empty draft cannot open desktop", Error(() => desktop.StartAsync(project, " ",
                CancellationToken.None).GetAwaiter().GetResult()) is T3BridgeException && opens == 5);
        }

        private static void CancelTest()
        {
            using (var cancel = new CancellationTokenSource())
            {
                Task<string> pending = bridge.SendAsync("hang", "x", null, cancel.Token);
                string pidFile = Path.Combine(root, "pid");
                Check("fake started", SpinWait.SpinUntil(() => File.Exists(pidFile) && new FileInfo(pidFile).Length > 0, 10000));
                int pid = int.Parse(File.ReadAllText(pidFile));
                Check("second send refused", Error(() => Send("echo", "x")).Message.Contains("hâlâ bekleniyor"));
                cancel.Cancel();
                Check("cancel throws", Error(() => pending.GetAwaiter().GetResult()) is OperationCanceledException);
                Check("cancel ends the child process", SpinWait.SpinUntil(() => Process.GetProcesses().All(p => p.Id != pid), 5000));
                Check("usable after cancel", Send("echo", "x") == "x");
            }
        }

        private static void StatusTest()
        {
            var seen = new List<string>();
            var context = new CountingContext();
            SynchronizationContext.SetSynchronizationContext(context);
            Task<string> task = bridge.SendAsync("slow", "x", s => { lock (seen) seen.Add(s); throw new ObjectDisposedException("form"); }, CancellationToken.None);
            SynchronizationContext.SetSynchronizationContext(null);
            Check("status errors do not lose the reply", task.GetAwaiter().GetResult() == "x");
            Check("status uses the caller's context", context.Posts >= 3 && seen.Count == context.Posts);
            Check("status shows waiting", seen.Any(s => s.StartsWith("Yanıt bekleniyor")));
        }

        private static void ListTest()
        {
            string one = Directory.CreateDirectory(Path.Combine(root, "bir & iki")).FullName;
            string none = Directory.CreateDirectory(Path.Combine(root, "none")).FullName;
            bridge.ProjectFolders.Clear();
            bridge.ProjectFolders.AddRange(new[] { none, Path.Combine(root, "yok"), one });
            Dictionary<string, string> list = bridge.ListAsync(CancellationToken.None).GetAwaiter().GetResult();
            Check("list order and titles", string.Join("|", list.Select(p => p.Key + "=" + p.Value)) == "new=Yeni başlık|old=(başlıksız)");
            bridge.ProjectFolders.Remove(one);
            Check("no project", Error(() => bridge.ListAsync(CancellationToken.None).GetAwaiter().GetResult()).Message.Contains("projesi bulunamadı"));
        }

        // ---- fake t3 ----

        private static int FakeT3(string[] args)
        {
            var utf8 = new UTF8Encoding(false);
            Stream stdout = Console.OpenStandardOutput();
            Action<string> print = s => { byte[] b = utf8.GetBytes(s); stdout.Write(b, 0, b.Length); };
            if (Path.GetFileName(Environment.CurrentDirectory) == "new & özel")
            {
                string draft = new StreamReader(Console.OpenStandardInput(), utf8, true).ReadToEnd();
                if (string.Join(" ", args) == "thread list --json" && draft == "")
                {
                    File.AppendAllText("probes", "p");
                    if (File.ReadAllText("probes") == "p")
                    {
                        Console.Error.WriteLine("No running T3 Code server uses test.");
                        return 1;
                    }
                    print("[]");
                    return 0;
                }
                if (string.Join(" ", args) != "thread start --json --provider claudeAgent --model claude-sonnet-5-6 --option effort=high . -"
                    || draft != Message) return 99;
                File.AppendAllText("starts", "s");
                if (File.Exists("invalid")) { print("{}"); return 0; }
                if (File.Exists("lost")) { Console.Error.WriteLine("Could not reach the T3 Code server"); return 1; }
                print("{\"threadId\":\"" + Guid.NewGuid() + "\",\"runId\":\"r\"}");
                return 0;
            }
            if (args[1] == "list")
            {
                if (Path.GetFileName(Environment.CurrentDirectory) == "none")
                {
                    Console.Error.WriteLine("No T3 Code project matches '.'.");
                    return 1;
                }
                print("[{\"threadId\":\"old\",\"title\":\"\",\"updatedAt\":\"2026-01-01T00:00:00.000Z\"},"
                    + "{\"threadId\":\"bad&id\",\"title\":\"x\",\"updatedAt\":\"2026-03-01T00:00:00.000Z\"},"
                    + "{\"threadId\":\"new\",\"title\":\"Yeni\\nbaşlık\",\"updatedAt\":\"2026-02-01T00:00:00.000Z\"}]");
                return 0;
            }

            if (string.Join(" ",args)=="thread send --json queue -")
                return new StreamReader(Console.OpenStandardInput(),utf8,true).ReadToEnd()==Message ? 0 : 99;
            if (string.Join(" ", args) != "thread send --wait --json " + args[4] + " -") return 99;
            string input;
            using (var bytes = new MemoryStream())
            {
                Console.OpenStandardInput().CopyTo(bytes);
                input = utf8.GetString(bytes.ToArray());
                if (input.StartsWith("\uFEFF", StringComparison.Ordinal)) input = input.Substring(1); // As t3's TextDecoder does.
            }
            var json = new System.Web.Script.Serialization.JavaScriptSerializer();
            Func<string, string, string, int, int> result = (status, reply, error, code) =>
            {
                print(json.Serialize(new { threadId = args[4], runId = "r", status = status, reply = reply, error = error }));
                return code;
            };
            Func<string, int, int> fail = (text, code) => { Console.Error.WriteLine(text); return code; };
            switch (args[4])
            {
                case "echo": return result("completed", input, null, 0);
                case "slow": Thread.Sleep(6000); return result("completed", input, null, 0);
                case "hang":
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pid"), Process.GetCurrentProcess().Id.ToString());
                    Thread.Sleep(60000);
                    return 0;
                case "waiting": return result("waiting", null, null, 2);
                case "failed": return result("failed", null, "\u001b[31mkota\ndoldu\u001b[0m", 1);
                case "interrupted": return result("interrupted", null, null, 1);
                case "silent": return result("completed", null, null, 0);
                case "garbage": print("{oops"); return 0;
                case "down": return fail("No running T3 Code server uses X. Start T3 Code, then retry.", 1);
                case "lost": return fail("Could not reach the T3 Code server at X.", 1);
                case "gone": return fail("Thread gone is no longer available.", 1);
                default: return fail("something odd", 7);
            }
        }

        // ---- installed t3, read-only ----

        private static int Smoke()
        {
            string cli = T3Cli.Find();
            Check("t3 found", cli != null);
            if (cli == null) return 1;
            // Only counts are printed: titles are the user's data.
            int count = new T3Bridge().ListAsync(CancellationToken.None).GetAwaiter().GetResult().Count;
            Check("list threads (" + count + ")", count >= 0);
            // The CLI refuses an empty message before it contacts the server, so this sends nothing
            // but proves that the real argument line and "-" (stdin) are accepted.
            T3CliResult empty = T3Cli.RunAsync(cli, "thread send --wait --json chibi-smoke-no-such-thread -", "",
                Path.GetDirectoryName(cli), TimeSpan.FromSeconds(30), CancellationToken.None).GetAwaiter().GetResult();
            Check("send arguments and stdin accepted", empty.ExitCode == 1 && empty.Error.Contains("The message is empty."));
            T3CliResult start = T3Cli.RunAsync(cli, T3Bridge.StartArguments, "",
                Path.GetDirectoryName(cli), TimeSpan.FromSeconds(30), CancellationToken.None).GetAwaiter().GetResult();
            Check("start arguments and stdin accepted", start.ExitCode == 1 && start.Error.Contains("The message is empty."));
            return failures == 0 ? 0 : 1;
        }

        // ---- helpers ----

        private static string Send(string id, string message)
        {
            return bridge.SendAsync(id, message, null, CancellationToken.None).GetAwaiter().GetResult();
        }

        private static Exception Error(Action action)
        {
            try { action(); }
            catch (Exception error) { return error; }
            return new Exception("(no error)");
        }

        private static void Fails(string name, string id, string text, bool mayHaveBeenDelivered)
        {
            Exception error = Error(() => Send(id, "x"));
            var known = error as T3BridgeException;
            bool ok = known != null && known.Message.Contains(text) && known.MayHaveBeenDelivered == mayHaveBeenDelivered;
            Check(name + (ok ? "" : " -> " + error.GetType().Name + ": " + error.Message), ok);
        }

        private static void Check(string name, bool ok)
        {
            Console.WriteLine((ok ? "ok    " : "FAIL  ") + name);
            if (!ok) failures++;
        }

        private sealed class CountingContext : SynchronizationContext
        {
            public int Posts;

            public override void Post(SendOrPostCallback callback, object state)
            {
                Interlocked.Increment(ref Posts);
                callback(state);
            }
        }
    }
}
