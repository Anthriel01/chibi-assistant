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
        string target,title;
        bool sending,listing,uncertain;
        string TargetHint { get { return string.IsNullOrEmpty(target) ? "Menüden T3 sohbetini seç" : "Enter  →  "+title; } }

        void InitTarget()
        {
            try
            {
                if(File.Exists(FoldersFile))
                    foreach(string path in File.ReadLines(FoldersFile)) AddFolder(path);
            }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
            try
            {
                if(File.Exists(settings))
                {
                    var lines=File.ReadAllLines(settings);
                    if(lines.Length==2) {target=lines[0];title=lines[1];}
                }
            }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
            targets.DropDownItems.Add("Sohbetler…");
            targets.DropDownOpening+=delegate { RefreshTargets(); };
        }

        string EngineFile { get { return Path.Combine(Path.GetDirectoryName(settings),"engine.txt"); } }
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
                Badge("T3 sohbetini seç");
            }
            catch(IOException) { Badge("Klasör yalnızca bu oturumda geçerli"); }
            catch(UnauthorizedAccessException) { Badge("Klasör yalnızca bu oturumda geçerli"); }
        }

        // Audio leaves this computer only after the cloud engine is chosen here.
        ToolStripMenuItem EngineMenu()
        {
            try { Dictation.UseAgy=Dictation.AgyInstalled && File.Exists(EngineFile) && File.ReadAllText(EngineFile).Trim()=="agy"; }
            catch(IOException) { Dictation.UseAgy=false; }
            catch(UnauthorizedAccessException) { Dictation.UseAgy=false; }
            var root=new ToolStripMenuItem("Ses çözücü");
            var local=new ToolStripMenuItem("Bu bilgisayar · hızlı, daha az doğru") {Checked=!Dictation.UseAgy};
            var cloud=new ToolStripMenuItem("AGY hesabım · en doğru, ses Google'a gider") {Checked=Dictation.UseAgy,Enabled=Dictation.AgyInstalled};
            EventHandler pick=delegate(object sender,EventArgs e) {
                Dictation.UseAgy=sender==cloud;
                cloud.Checked=Dictation.UseAgy;local.Checked=!Dictation.UseAgy;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(EngineFile));
                    File.WriteAllText(EngineFile,Dictation.UseAgy ? "agy" : "local");
                    Badge(Dictation.UseAgy ? "Ses AGY ile çözülecek" : "Ses bu bilgisayarda çözülecek");
                }
                catch(IOException) { Badge("Ses seçimi kaydedilemedi"); }
                catch(UnauthorizedAccessException) { Badge("Ses seçimi kaydedilemedi"); }
            };
            local.Click+=pick;cloud.Click+=pick;
            root.DropDownItems.Add(cloud);root.DropDownItems.Add(local);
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
                targets.DropDownItems.Clear();
                foreach(var pair in items)
                {
                    string id=pair.Key, name=pair.Value;
                    string label=(name.Length>49 ? name.Substring(0,48)+"…" : name)+"   ·   "+id.Substring(Math.Max(0,id.Length-6));
                    var item=new ToolStripMenuItem(label.Replace("&","&&")) {Checked=id==target,ToolTipText=name};
                    item.Click+=delegate {
                        target=id;title=name;
                        Badge("Hedef   ·   "+name);
                        try
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(settings));
                            File.WriteAllLines(settings,new[]{id,name});
                        }
                        catch(IOException) {Badge("Seçim bu oturumda geçerli");}
                        catch(UnauthorizedAccessException) {Badge("Seçim bu oturumda geçerli");}
                        input.Focus();
                    };
                    targets.DropDownItems.Add(item);
                }
            }
            catch(Exception ex)
            {
                if(IsDisposed) return;
                targets.DropDownItems.Clear();
                targets.DropDownItems.Add("T3 bağlantısını kontrol et");
                Badge(ex.Message);
            }
            finally { listing=false; }
            if(IsDisposed) return;
            targets.DropDownItems.Add("Proje klasörü ekle…",null,delegate {
                using(var pick=new FolderBrowserDialog {Description="T3 proje klasörü",ShowNewFolderButton=false})
                    if(pick.ShowDialog(this)==DialogResult.OK)
                    {
                        RememberFolder(pick.SelectedPath);
                        RefreshTargets();
                    }
            });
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
            if(string.IsNullOrEmpty(target))
            {
                menu.Show(this,new System.Drawing.Point(0,0),ToolStripDropDownDirection.AboveLeft);
                targets.ShowDropDown();return;
            }
            // Freeze text and destination in the same UI event. No response window, retries or polling.
            string text=input.Text, id=target;
            sending=true;send.Enabled=false;
            input.Clear();input.ClearUndo();ActiveControl=null;Badge("Gönderiliyor…");
            try
            {
                await bridge.QueueAsync(id,text,lifetime.Token);
                if(!IsDisposed) Badge("T3’e iletildi");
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
                if(!IsDisposed) send.Enabled=true;
            }
        }
    }
}
