using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace Chibi
{
    internal sealed partial class Dock : Form
    {
        readonly Theatre stage;
        readonly VoiceSession voice=new VoiceSession();
        readonly Button mic,stop,send;
        readonly TextBox input;
        readonly Label prompt;
        readonly Sprite plate=new Sprite(true);
        readonly Bitmap skin;
        readonly Timer taps=new Timer {Interval=SystemInformation.DoubleClickTime};
        readonly ToolTip hint=new ToolTip();
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly NotifyIcon tray;
        bool listening,dragging,moved,hidden;
        string notice,voiceLabel;
        Point down,origin;
        readonly int inset;

        public Dock()
        {
            Text="Chibi Assistant";
            AutoScaleMode=AutoScaleMode.None;
            ForeColor=Style.Cream; BackColor=Style.Ink; Font=new Font("Segoe UI",10);
            FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; TopMost=true;
            StartPosition=FormStartPosition.Manual;
            float dpi;
            using(var g=Graphics.FromHwnd(IntPtr.Zero)) dpi=g.DpiX/96f;
            int unit=Math.Max(SystemInformation.MinWindowTrackSize.Height,(int)Math.Round(36*dpi));
            inset=(int)Math.Round(17*dpi);
            ClientSize=new Size(Math.Max(270,(int)(266*dpi)),unit);
            skin=Style.Backplate(Width+2*inset,Height+inset);
            var area=Screen.PrimaryScreen.WorkingArea;
            Location=new Point(area.Right-Width-64,area.Bottom-Height-35);
            stage=new Theatre(Path.Combine(Art.Root,"Mavi"),delegate(bool busy) { });
            stage.Height=(int)(140*dpi);
            mic=Style.Button(this,"\uE720",0,0,unit,unit,Tap);
            mic.Font=new Font("Segoe MDL2 Assets",13);
            mic.AccessibleName="Mikrofon";
            send=Style.Button(this,"\uE724",Width-2*unit,0,unit,unit,delegate{Submit();});
            send.Font=new Font("Segoe MDL2 Assets",12);send.AccessibleName="Gönder";
            send.ForeColor=Style.Clay;
            stop=Style.Button(this,"•••",Width-unit,0,unit,unit,delegate {
                if(listening || taps.Enabled) Off(); else menu.Show(this,new Point(0,0),ToolStripDropDownDirection.AboveLeft);
            });
            input=new TextBox { BorderStyle=BorderStyle.None,BackColor=Style.Ink,ForeColor=Style.Cream,
                Font=Font,Width=Width-3*unit-12,Left=unit+6,MaxLength=T3Bridge.MaxMessageLength,
                AccessibleName="T3 mesajı",TabIndex=0 };
            input.Top=(Height-input.PreferredHeight)/2;
            Controls.Add(input);
            prompt=new Label { Bounds=input.Bounds,ForeColor=Style.Quiet,BackColor=Style.Ink,
                Cursor=Cursors.IBeam,UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true };
            prompt.Click+=delegate { input.Focus(); };
            Controls.Add(prompt);
            prompt.BringToFront();
            input.KeyDown+=delegate(object o,KeyEventArgs e) {
                if(e.KeyCode==Keys.Enter) {e.SuppressKeyPress=true; Submit();}
                if(e.KeyCode==Keys.Escape) {e.SuppressKeyPress=true;Off();ActiveControl=null;}
            };
            input.TextChanged+=delegate { prompt.Visible=!input.Focused && input.TextLength==0; if(!hidden) stage.Activity(); };
            input.GotFocus+=delegate { prompt.Visible=false; if(!listening) Badge(null); };
            input.LostFocus+=delegate {prompt.Visible=input.TextLength==0;};
            hint.SetToolTip(mic,"Tek tık   ·   Mavi diye seslen\nÇift tık   ·   Şimdi konuş");
            hint.SetToolTip(stop,"Seçenekler");
            taps.Tick+=delegate { StartVoice(true); };
            voice.Dispatch=Post;
            voice.Status+=s=> {
                if(!listening) return;
                if(s.StartsWith("Ses hatası") || s.Contains("algılanmadı")) Badge(s);
                else if(s!="Kapalı") { voiceLabel=s;ShowLabel(); }
            };
            voice.Draft+=s=> {
                if(!listening) return;
                string words=System.Text.RegularExpressions.Regex.Replace(s,@"\s+"," ").Trim();
                int before=input.SelectionStart, length=input.SelectionLength;
                bool editing=input.Focused && before<input.TextLength;
                input.AppendText((input.TextLength>0 ? " " : "")+words);
                if(editing) input.Select(before,length);
                else if(!input.Focused) input.Select(0,0);
                input.ScrollToCaret();
                protect.Restart();
                if(!Dictation.LastUsedWhisper) Badge("Vosk · Whisper kullanılamadı");
            };
            voice.Finished+=()=>SetMic(false);
            InitTarget();
            stage.Star.MouseDown+=Grab;
            stage.Star.MouseMove+=Drag;
            stage.Star.MouseUp+=Release;
            stage.Star.MouseCaptureChanged+=delegate {
                if(dragging && !stage.Star.Capture && Control.MouseButtons!=MouseButtons.None) dragging=false;
            };
            stage.Star.ContextMenuStrip=ContextMenuStrip=menu;
            MakeMenu();
            tray=new NotifyIcon { Text=Text,Visible=true,ContextMenuStrip=menu,Icon=SystemIcons.Application };
            tray.DoubleClick+=delegate { SetHidden(!hidden); };
            Shown+=delegate {
                Reposition(Location); Owner=plate; BringToFront(); ShowLabel();
            };
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=DisplayChanged;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        void Post(Action action)
        {
            try {if(IsHandleCreated && !IsDisposed) BeginInvoke(new Action(delegate { if(!IsDisposed && !Disposing) action(); })); }
            catch(InvalidOperationException) { }
        }

        void DisplayChanged(object sender,EventArgs e) { Post(delegate {Reposition(Location);}); }
        void Badge(string s) { notice=s; ShowLabel(); }
        void ShowLabel()
        {
            string label=(listening ? voiceLabel : null) ?? notice ?? "Mesaj yaz…";
            prompt.Text=label;
            hint.SetToolTip(prompt,notice ?? TargetHint);
            Cue(input.Handle,0x1501,new IntPtr(1),label);
            hint.SetToolTip(input,notice ?? TargetHint);
            hint.SetToolTip(send,TargetHint);
        }
        void Tap(object sender,EventArgs e)
        {
            if(listening) { Off();return; }
            if(taps.Enabled) { StartVoice(false);return; }
            taps.Start();mic.ForeColor=Style.Clay;stop.Text="×";
            Badge("Bir kez daha…");
        }

        void StartVoice(bool warm)
        {
            taps.Stop();
            stage.Reset();
            voiceLabel="Hazırlanıyor…";
            SetMic(true);
            try { voice.Start(warm,"Mavi"); }
            catch(Exception ex) { SetMic(false); Badge(ex.Message); }
        }
        void SetMic(bool on)
        {
            listening=on;mic.ForeColor=on ? Style.Clay : Style.Cream; stop.Text=on ? "×" : "•••";
            hint.SetToolTip(stop,on ? "Mikrofonu kapat" : "Seçenekler");
            if(!on) {voiceLabel=null;if(notice=="Bir kez daha…") notice=null;}
            ShowLabel();
        }
        void Off() {taps.Stop(); voice.Stop(); SetMic(false);}
        void Grab(object sender,MouseEventArgs e)
        {
            if(e.Button!=MouseButtons.Left) return;
            down=Cursor.Position;origin=Location;dragging=true;moved=false;
            stage.Star.Capture=true;
        }
        void Drag(object sender,MouseEventArgs e)
        {
            if(!dragging) return;
            int dx=Cursor.Position.X-down.X,dy=Cursor.Position.Y-down.Y;
            if(!moved && Math.Abs(dx)+Math.Abs(dy)<5) return;
            moved=true;Reposition(new Point(origin.X+dx,origin.Y+dy));
        }
        void Release(object sender,MouseEventArgs e)
        {
            if(!dragging) return;
            dragging=false;stage.Star.Capture=false;
            if(!moved) stage.React();
        }

        void Reposition(Point pos)
        {
            Rectangle a=Screen.FromPoint(new Point(pos.X+Width/2,pos.Y)).WorkingArea;
            Location=new Point(Math.Max(a.Left+inset,Math.Min(pos.X,a.Right-Width-inset)),
                Math.Max(a.Top+stage.Height+4,Math.Min(pos.Y,a.Bottom-Height-inset)));
            stage.MoveTo(new Point(Left+Width/2,Top-inset/2-2));
            if(!dragging) stage.Reset();
            if(!hidden) plate.Place(skin,Left+Width/2,Bottom+inset/2,192,false);
        }
        void SetHidden(bool value)
        {
            hidden=value;
            if(value) { Off();Hide();plate.Hide();stage.Pause(true); }
            else { Reposition(Location);Show();BringToFront();stage.Pause(false); }
        }
        void MakeMenu()
        {
            menu.Items.Add(targets);
            var scenes=new ToolStripMenuItem("Sahne oynat");
            for(int i=0;i<Scenes.Names.Length;i++)
            {
                var which=(Scene)i;
                scenes.DropDownItems.Add(Scenes.Names[i],null,delegate { if(hidden) SetHidden(false);stage.Play(which); });
            }
            menu.Items.Add(scenes);
            var rest=new ToolStripMenuItem("Dinlen");
            rest.DropDownItems.Add("Otur",null,delegate { stage.Pose(Cel.Sit); });
            rest.DropDownItems.Add("Düşün",null,delegate { stage.Pose(Cel.Think); });
            rest.DropDownItems.Add("Uyu",null,delegate { stage.Pose(Cel.Sleep); });
            menu.Items.Add(rest);
            var packs=new ToolStripMenuItem("Karakter");
            foreach(string path in Directory.GetDirectories(Art.Root))
            {
                string dir=path;
                packs.DropDownItems.Add(Path.GetFileName(dir),null,delegate { Change(dir); });
            }
            packs.DropDownItems.Add("Kendi paketimi aç…",null,delegate {
                using(var picker=new FolderBrowserDialog {Description="hero.png veya portrait.png içeren klasör",ShowNewFolderButton=false})
                    if(picker.ShowDialog()==DialogResult.OK) Change(picker.SelectedPath);
            });
            menu.Items.Add(packs);
            var size=new ToolStripMenuItem("Boyut");
            foreach(int h in new[]{104,148,192})
                size.DropDownItems.Add(h+" px",null,delegate {stage.Height=h;Reposition(Location);});
            menu.Items.Add(size);
            var lang=new ToolStripMenuItem("Dikte dili");
            foreach(string mode in new[]{"tr","auto","en"})
            {
                var choice=new ToolStripMenuItem(mode=="tr" ? "Türkçe + teknik terimler" : mode=="auto" ? "Otomatik / multilingual" : "English");
                choice.Checked=mode=="tr";
                choice.Click+=delegate {
                    foreach(ToolStripMenuItem item in lang.DropDownItems) item.Checked=item==choice;
                    Dictation.Language=mode;
                    Badge(Dictation.Installed ? choice.Text : "Whisper kurulu değil");
                };
                lang.DropDownItems.Add(choice);
            }
            menu.Items.Add(lang);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Göster / gizle",null,delegate { SetHidden(!hidden); });
            menu.Items.Add("Çıkış",null,delegate { Close(); });
        }
        void Change(string folder)
        {
            try {stage.Load(folder);stage.Reset();Badge(Path.GetFileName(folder));}
            catch(Exception) { MessageBox.Show("Paket açılamadı. Geçerli bir hero.png veya portrait.png seç.",Text); }
        }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=DisplayChanged;
            tray.Visible=false;tray.Dispose();taps.Dispose();voice.Dispose();stage.Dispose();
            Owner=null;
            lifetime.Cancel();lifetime.Dispose();skin.Dispose();plate.Dispose();hint.Dispose();menu.Dispose();
            base.OnFormClosed(e);
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if(sending && e.CloseReason==CloseReason.UserClosing)
            {
                e.Cancel=true;
                hint.Show("T3’e teslim sürüyor. Gönderimden sonra kapatabilirsin.",this,0,-35,4000);
            }
            base.OnFormClosing(e);
        }
    }
}
