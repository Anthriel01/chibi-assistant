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
        readonly VoiceSession voice;
        readonly Button mic,type,send;
        readonly Font glyphs=new Font("Segoe MDL2 Assets",13), serif=new Font("Georgia",14,FontStyle.Bold|FontStyle.Italic);
        readonly TextBox input;
        readonly Label prompt;
        readonly Sprite plate=new Sprite(true);
        readonly Bitmap skin;
        readonly Timer taps=new Timer {Interval=SystemInformation.DoubleClickTime};
        readonly ToolTip hint=new ToolTip { ShowAlways=true };
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly NotifyIcon tray;
        bool listening,dragging,moved,hidden;
        string notice,voiceLabel;
        Point down,origin;
        readonly int inset;
        readonly float dpi;

        public Dock() : this(new VoiceSession(),new T3Bridge(),null) { }

        // Tests pass a silent session, an offline bridge and their own destination file.
        internal Dock(VoiceSession session,T3Bridge link,string destination)
        {
            voice=session;bridge=link;
            settings=destination ?? DefaultSettings;
            Text="Chibi Assistant";
            AutoScaleMode=AutoScaleMode.None;
            ForeColor=Style.Cream; BackColor=Style.Ink; Font=new Font("Segoe UI",10);
            FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; TopMost=true;
            StartPosition=FormStartPosition.Manual;
            using(var g=Graphics.FromHwnd(IntPtr.Zero)) dpi=g.DpiX/96f;
            int unit=Math.Max(SystemInformation.MinWindowTrackSize.Height,(int)Math.Round(36*dpi));
            inset=(int)Math.Round(17*dpi);
            ClientSize=new Size(Math.Max(270,(int)(266*dpi)),unit);
            skin=Style.Backplate(Width+2*inset,Height+inset);
            var area=Screen.PrimaryScreen.WorkingArea;
            Location=new Point(area.Right-Width-64,area.Bottom-Height-35);
            stage=new Theatre(Path.Combine(Art.Root,"Mavi"),delegate(bool busy) { });
            stage.Height=(int)(140*dpi);
            mic=Style.Button(this,Style.MicGlyph,0,0,unit,unit,Tap);
            mic.Font=glyphs;
            mic.AccessibleName="Mikrofon";
            send=Style.Button(this,"\uE724",Width-2*unit,0,unit,unit,delegate{Submit();});
            send.Font=glyphs;send.AccessibleName="Gönder";
            send.ForeColor=Style.Clay;
            type=Style.Button(this,"T",Width-unit,0,unit,unit,delegate { Toggle(false); });
            type.Font=serif;type.AccessibleName="Küçült";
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
            };
            input.TextChanged+=delegate { prompt.Visible=!input.Focused && input.TextLength==0; if(!hidden) stage.Activity(); RefreshHud(); };
            input.GotFocus+=delegate { prompt.Visible=false; };
            input.KeyPress+=delegate(object o,KeyPressEventArgs e) {
                if(notice!=null && !char.IsControl(e.KeyChar)) Badge(null);
            };
            input.LostFocus+=delegate {prompt.Visible=input.TextLength==0;};
            hint.SetToolTip(type,"Küçült   ·   Esc");
            taps.Tick+=delegate { StartVoice(true); };
            voice.Dispatch=Post;
            voice.Status+=s=> {
                if(!listening) return;
                if(s.StartsWith("Ses hatası") || s.Contains("algılanmadı"))
                {
                    Badge(s);
                    if(inTray && trayMic.Button.Visible)
                        trayMic.Button.ShowBalloonTip(5000,Text,s,ToolTipIcon.Warning);
                }
                else if(s!="Kapalı") { voiceLabel=s;Heard(s);ShowLabel(); }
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
                Flash("Taslak hazır   ·   T");
                if(Dictation.Last==Dictation.Engine.Vosk) Badge("Taslak hazır · T · Yedek tanıyıcı");
                else if(Dictation.UseAgy && Dictation.Last==Dictation.Engine.Whisper) Badge("Taslak hazır · T · AGY yanıt vermedi");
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
            InitHud();
            InitDisplay();
            MakeMenu();
            tray=new NotifyIcon { Text=Text,Visible=true,ContextMenuStrip=menu,Icon=AppIcon() };
            tray.DoubleClick+=delegate { SetHidden(!hidden); };
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=DisplayChanged;
        }

        static Icon AppIcon()
        {
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application; }
            catch(ArgumentException) { return SystemIcons.Application; }
            catch(IOException) { return SystemIcons.Application; }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        void Post(Action action)
        {
            try {if(IsHandleCreated && !IsDisposed) BeginInvoke(new Action(delegate { if(!IsDisposed && !Disposing) action(); })); }
            catch(InvalidOperationException) { }
        }

        void DisplayChanged(object sender,EventArgs e) { Post(delegate {
            Reposition(dockOrigin);
            if(inTray && open) PlaceTrayEditor();
        }); }
        void Badge(string s) { notice=s; Flash(s); ShowLabel(); }
        void ShowLabel()
        {
            string label=(listening ? voiceLabel : null) ?? notice ?? "Mesaj yaz…";
            prompt.Text=label;
            hint.SetToolTip(prompt,notice ?? TargetHint);
            Cue(input.Handle,0x1501,new IntPtr(1),label);
            hint.SetToolTip(input,notice ?? TargetHint);
            hint.SetToolTip(send,TargetHint);
            RefreshHud();
        }
        void Tap(object sender,EventArgs e)
        {
            if(hidden || barHidden) return;
            if(listening)
            {
                if(voice.Finish()) { voiceLabel="Çözümleniyor…";ShowLabel(); }
                else Off();
                return;
            }
            if(taps.Enabled) { StartVoice(false);return; }
            taps.Start();mic.ForeColor=Style.Clay;
            Badge("Bir kez daha…");
        }

        void StartVoice(bool warm)
        {
            taps.Stop();
            if(hidden || barHidden) return;
            if(open) Toggle(false);
            stage.Reset();
            flash=null;voiceLabel="Hazırlanıyor…";
            SetMic(true);
            try { voice.Start(warm,"Mavi"); }
            catch(Exception ex) { SetMic(false); Badge(ex.Message); }
        }
        void SetMic(bool on)
        {
            listening=on;mic.ForeColor=on ? Style.Clay : Style.Cream; mic.Text=on ? Style.CrossGlyph : Style.MicGlyph;
            mic.AccessibleName=on ? "Mikrofonu kapat" : "Mikrofon";
            if(!on) voiceLabel=null;
            if(notice=="Bir kez daha…" || (on && notice!=null && notice.StartsWith("Ses hatası"))) notice=null;
            if(flash=="Bir kez daha…") flash=null;
            ShowLabel();
        }
        void Off() {taps.Stop(); voice.Stop(); SetMic(false);}
        void Grab(object sender,MouseEventArgs e)
        {
            if(e.Button!=MouseButtons.Left) return;
            down=Cursor.Position;origin=dockOrigin;dragging=true;moved=false;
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
            dockOrigin=HudLayout.Dock(pos,Size,a,inset,stage.Height,inTray || barHidden);
            if(!inTray || (!open && !beam.Enabled)) Location=dockOrigin;
            stage.MoveTo(new Point(dockOrigin.X+Width/2,dockOrigin.Y-inset/2-2));
            if(!dragging) stage.Reset();
            PlaceHud();
        }
        void SetHidden(bool value)
        {
            hidden=value;
            if(value) { Off();HideHud();stage.Pause(true); }
            else { Reposition(dockOrigin);if(!barHidden) SettleHud(false);stage.Pause(false); }
            UpdateDisplayMenu();
        }
        void MakeMenu()
        {
            AddDisplayMenu();
            menu.Items.Add(targets);
            var scenes=new ToolStripMenuItem("Sahne oynat");
            for(int i=0;i<Scenes.Names.Length;i++)
            {
                var which=(Scene)i;
                if(which==Scene.Duel)
                {
                    var duel=new ToolStripMenuItem(Scenes.Names[i]);
                    duel.DropDownItems.Add("Sıradaki tarz",null,delegate { if(hidden) SetHidden(false);stage.Play(Scene.Duel); });
                    for(int j=0;j<Scenes.DuelStyles.Length;j++)
                    {
                        int style=j;
                        duel.DropDownItems.Add(Scenes.DuelStyles[j],null,delegate {
                            if(hidden) SetHidden(false);
                            stage.Play(Scene.Duel,false,style);
                        });
                    }
                    scenes.DropDownItems.Add(duel);
                    continue;
                }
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
                packs.DropDownItems.Add(Path.GetFileName(dir)=="Kivilcim" ? "Kıvılcım · Piksel" : Path.GetFileName(dir),null,delegate { Change(dir); });
            }
            packs.DropDownItems.Add("Kendi paketimi aç…",null,delegate {
                using(var picker=new FolderBrowserDialog {Description="hero.png veya portrait.png içeren klasör",ShowNewFolderButton=false})
                    if(picker.ShowDialog()==DialogResult.OK) Change(picker.SelectedPath);
            });
            menu.Items.Add(packs);
            var size=new ToolStripMenuItem("Boyut");
            foreach(int h in new[]{104,148,192})
                size.DropDownItems.Add(h+" px",null,delegate {stage.Height=h;Reposition(dockOrigin);});
            menu.Items.Add(size);
            menu.Items.Add(EngineMenu());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(assistantItem);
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
            CloseHud();
            Owner=null;
            lifetime.Cancel();lifetime.Dispose();skin.Dispose();plate.Dispose();hint.Dispose();menu.Dispose();
            base.OnFormClosed(e);
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if(sending && e.CloseReason==CloseReason.UserClosing)
            {
                e.Cancel=true;
                const string wait="T3’e teslim sürüyor. Gönderimden sonra kapatabilirsin.";
                if(Visible) hint.Show(wait,this,0,-35,4000); else { Flash(wait);RefreshHud(); }
            }
            base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if(disposing) { glyphs.Dispose();serif.Dispose(); }
        }
    }
}
