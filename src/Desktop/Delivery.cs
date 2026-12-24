using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Chibi
{
    internal sealed partial class Dock
    {
        [DllImport("user32.dll", EntryPoint="SendMessageW",CharSet=CharSet.Unicode)]
        static extern IntPtr Cue(IntPtr hwnd, int msg,IntPtr w,string text);
        readonly T3Bridge bridge;
        readonly ToolStripMenuItem targets=new ToolStripMenuItem("T3 sohbeti");
        readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        readonly Stopwatch protect=new Stopwatch();
        readonly string settings;
        static readonly string DefaultSettings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ChibiAssistant","destination.txt");
        string target,title,newFolder;
        readonly ToolStripMenuItem existing=new ToolStripMenuItem("Bu kez mevcut sohbete gönder");
        bool sending,listing,uncertain;
        string TargetHint { get { return target==null ? "Yeni sohbet · Sonnet 5.6 High · "+ProjectName(newFolder) : "Bu kez  →  "+title; } }

        void InitTarget()
        {
            try
            {
                if(File.Exists(FoldersFile))
                    foreach(string path in File.ReadLines(FoldersFile)) AddFolder(path);
            }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
            // A previous version stored a thread id. Never route a new draft there implicitly.
            newFolder=bridge.ProjectFolders[0];
            targets.DropDownItems.Add("Yeni sohbet");
            targets.DropDownOpening+=delegate { BuildTargets(); };
            existing.DropDownItems.Add("Sohbetler…");
            existing.DropDownOpening+=delegate { RefreshTargets(); };
        }

        string ProjectName(string path)
        {
            return path==bridge.ProjectFolders[0] ? "Scratch" : Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar));
        }

        void BuildTargets()
        {
            targets.DropDownItems.Clear();
            targets.DropDownItems.Add(new ToolStripMenuItem("Yeni sohbet · Sonnet 5.6 High") {Enabled=false});
            foreach(string path in bridge.ProjectFolders)
            {
                string folder=path;
                var item=new ToolStripMenuItem(ProjectName(folder).Replace("&","&&")) {
                    Checked=target==null && folder==newFolder,ToolTipText=folder
                };
                item.Click+=delegate {
                    newFolder=folder;
                    target=title=null;
                    Badge(TargetHint);
                };
                targets.DropDownItems.Add(item);
            }
            targets.DropDownItems.Add("Proje klasörü ekle…",null,delegate {
                using(var pick=new FolderBrowserDialog {Description="T3 proje klasörü",ShowNewFolderButton=false})
                    if(pick.ShowDialog(this)==DialogResult.OK) RememberFolder(pick.SelectedPath);
            });
            targets.DropDownItems.Add(new ToolStripSeparator());
            targets.DropDownItems.Add(existing);
        }

        string FoldersFile { get { return Path.Combine(Path.GetDirectoryName(settings),"projects.txt"); } }

        // Restore only local absolute paths. Listing checks existence on a worker, never during startup.
        bool AddFolder(string path)
        {
            if(path.Length<3 || !char.IsLetter(path[0]) || path[1]!=':' || path[2]!='\\' ||
                path.IndexOfAny(Path.GetInvalidPathChars())>=0) return false;
            if(bridge.ProjectFolders.Exists(p=>String.Equals(p,path,StringComparison.OrdinalIgnoreCase))) return false;
            bridge.ProjectFolders.Add(path);
            return true;
        }

        internal void RememberFolder(string path)
        {
            if(path.StartsWith(@"\\",StringComparison.Ordinal)) { Badge("Yerel bir proje klasörü seç");return; }
            AddFolder(path);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settings));
                File.WriteAllLines(FoldersFile,bridge.ProjectFolders.GetRange(1,bridge.ProjectFolders.Count-1));
                Badge("Klasör eklendi · Menüden projeyi seç");
            }
            catch(IOException) { Badge("Klasör yalnızca bu oturumda geçerli"); }
            catch(UnauthorizedAccessException) { Badge("Klasör yalnızca bu oturumda geçerli"); }
        }

        // A saved choice from an older version must never grant cloud access.
        ToolStripMenuItem EngineMenu()
        {
            Dictation.UseAgy=false;
            var root=new ToolStripMenuItem("Ses çözücü");
            var local=new ToolStripMenuItem("Bu bilgisayar · Whisper + Vosk") {Checked=true};
            var cloud=new ToolStripMenuItem("AGY · bu oturumda sesi Google’a gönder…");
            root.DropDownOpening+=delegate { cloud.Enabled=Dictation.AgyInstalled && !listening && !taps.Enabled; };
            local.Click+=delegate {
                if(Dictation.UseAgy) Off();
                Dictation.UseAgy=false;
                local.Checked=true;cloud.Checked=false;
                Badge("Ses bu bilgisayarda çözülecek");
            };
            cloud.Click+=delegate {
                if(listening || taps.Enabled || Dictation.UseAgy || !Dictation.AgyInstalled) return;
                var choice=MessageBox.Show("Bu oturumdaki dikte kayıtları geçici bir ses dosyasına yazılır ve AGY ile Google’a gönderilir. "+
                    "Sesin bilgisayarında kalması için Hayır’ı seç. Devam edilsin mi?",
                    "Bulut üzerinden dikte",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2);
                if(choice!=DialogResult.Yes || listening || taps.Enabled) return;
                Dictation.UseAgy=true;
                cloud.Checked=true;local.Checked=false;
                Badge("AGY açık · ses Google’a gidecek");
            };
            root.DropDownItems.Add(local);root.DropDownItems.Add(cloud);
            return root;
        }

        async void RefreshTargets()
        {
            if(listing || IsDisposed) return;
            listing=true;
            try
            {
                var items=await bridge.ListAsync(lifetime.Token);
                if(IsDisposed) return;
                existing.DropDownItems.Clear();
                if(items.Count==0) existing.DropDownItems.Add("Sohbet bulunamadı");
                foreach(var pair in items)
                {
                    string id=pair.Key, name=pair.Value;
                    string label=(name.Length>49 ? name.Substring(0,48)+"…" : name)+"   ·   "+id.Substring(Math.Max(0,id.Length-6));
                    var item=new ToolStripMenuItem(label.Replace("&","&&")) {Checked=id==target,ToolTipText=name};
                    item.Click+=delegate {
                        target=id;title=name;
                        Badge(TargetHint);
                        input.Focus();
                    };
                    existing.DropDownItems.Add(item);
                }
            }
            catch(Exception ex)
            {
                if(IsDisposed) return;
                existing.DropDownItems.Clear();
                existing.DropDownItems.Add("T3 bağlantısını kontrol et");
                Badge(ex.Message);
            }
            finally { listing=false; }
        }

        async void Submit()
        {
            if(!open || beam.Enabled || !barReady || sending || string.IsNullOrWhiteSpace(input.Text)) return;
            if(protect.IsRunning && protect.ElapsedMilliseconds<750) {Badge("Yeni metni gözden geçir");return;}
            if(uncertain)
            {
                uncertain=false;
                protect.Restart();
                hint.Show("Önce T3’ü kontrol et. Yeniden göndermek için tekrar onayla.",this,0,-35,5000);
                return;
            }
            // Freeze both the destination and approved text before starting the desktop.
            string text=input.Text, id=target, folder=newFolder;
            targets.Enabled=false;
            sending=true;send.Enabled=false;
            input.Clear();input.ClearUndo();ActiveControl=null;Badge("Gönderiliyor…");
            try
            {
                if(id==null) await bridge.StartAsync(folder,text,lifetime.Token);
                else await bridge.QueueAsync(id,text,lifetime.Token);
                target=title=null;
                if(!IsDisposed) Badge(id==null ? "Yeni sohbet · Sonnet 5.6 High" : "T3’e iletildi");
            }
            catch(Exception ex)
            {
                if(IsDisposed) return;
                input.Text=text+(input.TextLength==0 ? "" : " "+input.Text);
                protect.Restart();
                var known=ex as T3BridgeException;
                uncertain=known==null || known.MayHaveBeenDelivered;
                string message=known!=null ? known.Message : "Teslim belirsiz. Önce T3’ü kontrol et.";
                Badge(message);
                if(Visible) hint.Show(message,this,0,-35,5000);
                if(!Visible || !ContainsFocus)
                    tray.ShowBalloonTip(7000,Text,"Gönderimi T3 Code’da kontrol et. Taslak çubukta kaldı.",ToolTipIcon.Warning);
            }
            finally
            {
                sending=false;
                if(!IsDisposed) targets.Enabled=send.Enabled=true;
            }
        }
    }
}
