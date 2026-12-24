using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Chibi;

// Runs the real desktop shell with a silent capture and an isolated fake t3 path.
class HudTests
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr attributes);
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process,int kind);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [StructLayout(LayoutKind.Sequential)]
    struct WindowRect { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out WindowRect bounds);
    static Rectangle Presented(Sprite window)
    {
        WindowRect r;
        if(!GetWindowRect(window.Handle,out r)) throw new Exception("Window has no screen bounds");
        return Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
    }
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);

    sealed class SilentCapture : IAudioCapture
    {
        public static int Live,Starts;
        public static volatile Action<byte[],int> Sink;
        public void Start(Action<byte[],int> frame) { Interlocked.Increment(ref Live);Starts++;Sink=frame; }
        public void Stop() { }
        public void Dispose() { if(Interlocked.Exchange(ref done,1)==0) {Sink=null;Interlocked.Decrement(ref Live);} }
        int done;
    }
    sealed class Deaf : IVoskRecognizer
    {
        static VoskDecodedResult None { get { return new VoskDecodedResult("",null); } }
        public int AcceptWaveform(byte[] pcm,int length) { return 0; }
        public VoskDecodedResult GetResult() { return None; }
        public VoskDecodedResult GetPartialResult() { return None; }
        public VoskDecodedResult GetFinalResult() { return None; }
        public void Reset() { }
        public void Dispose() { }
    }

    static Dock dock;
    static int checks;
    static Exception failure;

    static T Get<T>(string name)
    {
        return (T)typeof(Dock).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(dock);
    }
    static void Check(string what,bool ok)
    {
        if(!ok) throw new Exception("FAILED: "+what);
        checks++;Console.WriteLine("ok   "+what);
    }
    static bool Until(Func<bool> done,int ms)
    {
        var sw=Stopwatch.StartNew();
        while(!done()) { if(sw.ElapsedMilliseconds>ms) return false;Application.DoEvents();Thread.Sleep(3); }
        return true;
    }
    static void Pause(int ms) { Until(()=>false,ms); }
    static void Click(Control c)
    {
        var at=(IntPtr)((c.Height/2<<16)|(c.Width/2));
        SendMessage(c.Handle,0x201,(IntPtr)1,at);SendMessage(c.Handle,0x202,IntPtr.Zero,at);
    }
    static void Key(Control c,Keys key) { PostMessage(c.Handle,0x100,(IntPtr)(int)key,(IntPtr)1);Pause(30); }
    static void Tone(bool loud,int frames)
    {
        for(int f=0;f<frames;f++)
        {
            var pcm=new byte[1280];
            if(loud) for(int i=0;i<640;i++)
            {
                short v=(short)(9000*Math.Sin(i*2*Math.PI*220/16000));
                pcm[2*i]=(byte)v;pcm[2*i+1]=(byte)(v>>8);
            }
            var sink=SilentCapture.Sink;
            if(sink!=null) sink(pcm,pcm.Length);
            Pause(4);
        }
    }
    static Orb Mic { get { return Get<Orb>("micOrb"); } }
    static Orb Text { get { return Get<Orb>("textOrb"); } }
    static TextBox Input { get { return Get<TextBox>("input"); } }
    static bool Moving { get { return Get<System.Windows.Forms.Timer>("beam").Enabled; } }
    static bool Listening { get { return Get<bool>("listening"); } }
    static bool IsCompact { get { return !dock.Visible && !Moving && Mic.Window.Visible && Text.Window.Visible && !Get<Sprite>("plate").Visible; } }
    static bool IsOpen { get { return dock.Visible && !Moving && !Mic.Window.Visible && !Text.Window.Visible && Get<Sprite>("plate").Visible; } }
    static void Open() { Click(Text.Window);Check("T opens the bar",Until(()=>IsOpen,3000)); }
    static void Shut() { Click(Get<Button>("type"));Check("T in the bar returns to compact",Until(()=>IsCompact,3000)); }

    // Exercise the actual layered windows without showing the test desktop or waiting for idle timers.
    static void VerifySurfaceSizing()
    {
        var field=typeof(Sprite).GetField("surface",BindingFlags.Instance|BindingFlags.NonPublic);
        using(var art=new Art(Path.Combine(Art.Root,"Mavi")))
        using(var window=new Sprite(true))
        {
            var frame=art[Cel.Sit];
            int allocations=0;
            object previous=null;
            bool anchored=true;
            for(int scale=88;scale<193;scale++)
            {
                int w=(int)(frame.Width*(scale/192f)),h=(int)(frame.Height*(scale/192f));
                window.Place(frame,440,450,scale,false);
                anchored &= Presented(window)==new Rectangle(440-w/2,450-h,w,h);
                window.Place(frame,388,490,scale,false);
                anchored &= Presented(window)==new Rectangle(388-w/2,490-h,w,h);
                if(!anchored) throw new Exception("Scale "+scale+" expected "+w+"x"+h+" got "+Presented(window));
                object current=field.GetValue(window);
                if(previous!=current) allocations++;
                previous=current;
            }
            Check("zoom and cached moves preserve the exact baseline and width",anchored);
            Check("105 zoom steps use "+allocations+" backing buffers",allocations<=10);
        }
    }

    static void SceneCycles(Process me)
    {
        var stage=Get<Theatre>("stage");
        int height=stage.Height;
        var original=stage.Pack;
        int gdi=0,user=0,count=0;
        bool clean=true;
        for(int cycle=0;cycle<4;cycle++)
        {
            foreach(string pack in new[]{"Kivilcim","Poyraz","Mavi"})
            {
                stage.Load(Path.Combine(Art.Root,pack));
                stage.Height=pack=="Mavi" ? 148 : pack=="Kivilcim" ? 192 : 104;
                stage.Reset();
                foreach(Scene scene in Enum.GetValues(typeof(Scene)))
                {
                    stage.Play(scene);
                    for(int tick=1;tick<10 && stage.Playing;tick++) stage.StepFrame(tick*.64);
                    count++;
                }
                stage.Play(Scene.Doors);
                stage.StepFrame(.8);
                clean &= (stage.VisibleMask & 126)==126;
                stage.Play(Scene.Wave);
                clean &= stage.VisibleMask==1;
                stage.Pause(true);
                stage.StepRelease();
                clean &= stage.VisibleMask==0;
                stage.Pause(false);
                stage.StepRelease();
                clean &= stage.VisibleMask==1 && !stage.Playing;
            }
            Application.DoEvents();
            if(cycle==0) { gdi=GetGuiResources(me.Handle,0);user=GetGuiResources(me.Handle,1); }
        }
        int gdi2=GetGuiResources(me.Handle,0),user2=GetGuiResources(me.Handle,1);
        Check(count+" scene starts release guest windows on interruption and pause",clean);
        Check("scene cycles keep GDI "+gdi+" -> "+gdi2+", USER "+user+" -> "+user2,
            gdi>0 && user>0 && gdi2<=gdi+3 && user2<=user+3);
        stage.Load(original);
        stage.Height=height;
        stage.Reset();
        stage.StepRelease();
    }

    static void VerifyMonitorLayouts()
    {
        int cases=0;
        foreach(Rectangle area in new[]{new Rectangle(0,0,1920,1040),new Rectangle(-1280,80,1280,984),
            new Rectangle(216,-1080,1080,1040),new Rectangle(-720,-640,720,640)})
        foreach(double scale in new[]{1.0,1.25,1.5,1.75,2.0,2.25})
        foreach(int column in new[]{-1,0,1,2,3,4,5})
        foreach(int row in new[]{-1,1,3})
        {
            int inset=(int)Math.Round(17*scale),orb=(int)Math.Round(42*scale),gap=(int)Math.Round(10*scale);
            if(((orb+gap)&1)!=0) gap++;
            var bar=new Size(Math.Max(270,(int)(266*scale)),(int)(36*scale));
            var pos=new Point(area.Left+column*area.Width/4-bar.Width/2,area.Top+row*area.Height/2);
            int hero=(int)(140*scale);
            var origin=HudLayout.Dock(pos,bar,area,inset,hero);
            var center=new Point(origin.X+bar.Width/2,origin.Y+bar.Height/2);
            var buttons=new Rectangle(center.X-orb-gap/2,center.Y+orb/2-orb,2*orb+gap,orb);
            var note=HudLayout.Caption(area,center,orb,gap,(int)(8*scale),new Size((int)(254*scale),(int)(63*scale)));
            var full=Rectangle.Inflate(new Rectangle(origin,bar),inset,inset);
            if(!area.Contains(full) || !area.Contains(buttons) || !area.Contains(note) || note.IntersectsWith(buttons)
                || origin.Y-inset/2-2-hero*1.30<area.Top)
                throw new Exception("HUD outside "+area+" at "+scale+"x, bar "+full+" buttons "+buttons+" note "+note);
            cases++;
        }
        Check(cases+" monitor layouts keep controls, captions and resting hero visible",cases==504);
    }

    static void TrayPress(TrayControl icon,int clicks)
    {
        var down=typeof(NotifyIcon).GetMethod("OnMouseDown",BindingFlags.Instance|BindingFlags.NonPublic);
        down.Invoke(icon.Button,new object[]{new MouseEventArgs(MouseButtons.Left,clicks,0,0,0)});
    }
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]
    static extern int WindowStyle(IntPtr w,int index);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window,uint command);
    static bool Behind(Form window,Form cover)
    {
        IntPtr next=window.Handle;
        for(int i=0;i<100 && next!=IntPtr.Zero;i++)
        {
            next=GetWindow(next,3);
            if(next==cover.Handle) return true;
        }
        return false;
    }
    static bool Pinned(Form form)
    {
        return form.TopMost && (!form.IsHandleCreated || (WindowStyle(form.Handle,-20)&8)!=0);
    }
    static void VerifyTray()
    {
        var m=Get<TrayControl>("trayMic");
        var t=Get<TrayControl>("trayText");
        var stage=Get<Theatre>("stage");
        var bar=Get<ToolStripMenuItem>("barItem");
        var pin=Get<ToolStripMenuItem>("pinItem");
        Check("old cloud preference cannot enable uploads",!Dictation.UseAgy);
        Check("separate tray buttons replace the desktop pair",m.Button.Visible && t.Button.Visible &&
            m.Button.Icon!=null && t.Button.Icon!=null && m.Button.Icon!=t.Button.Icon && !Mic.Window.Visible && !Text.Window.Visible);
        Check("tray shortcuts share the assistant menu",m.Button.ContextMenuStrip==Get<ContextMenuStrip>("menu") &&
            t.Button.ContextMenuStrip==m.Button.ContextMenuStrip);
        Point home=stage.Home;
        Check("initially pinned",Pinned(stage.Star));
        pin.PerformClick();
        Check("unpin removes native topmost style",!stage.Star.TopMost && (WindowStyle(stage.Star.Handle,-20)&8)==0 && !dock.TopMost);
        stage.Play(Scene.Doors);stage.StepFrame(.8);
        var actors=(Sprite[])typeof(Theatre).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(stage);
        Check("new scene actors inherit unpin",actors.Count(a=>a!=null && a.Visible)>=7 &&
            actors.Where(a=>a!=null && a.Visible).All(a=>!a.TopMost && (WindowStyle(a.Handle,-20)&8)==0));
        stage.Reset();
        using(var cover=new Form {ShowInTaskbar=false})
        {
            cover.Show();cover.Activate();cover.BringToFront();
            Check("normal app can cover an unpinned assistant",Behind(stage.Star,cover));
            stage.Play(Scene.Doors);
            stage.StepFrame(.83);
            Check("new guest windows stay behind the covering app",actors.Where(a=>a!=null && a.Visible).All(a=>Behind(a,cover)));
            stage.StepFrame(1.4);
            stage.StepFrame(1.95);
            Check("returning hero stays behind the covering app",Behind(stage.Star,cover));
            stage.Reset();
        }
        TrayPress(t,1);TrayPress(t,2);
        Check("tray T opens once without pinning the transition",Moving && !Get<Sprite>("tube").TopMost && Until(()=>IsOpen,3000));
        Check("tray editor is focused without moving the character",Input.Focused && stage.Home==home &&
            !dock.TopMost && !Get<Sprite>("plate").TopMost && Screen.FromControl(dock).WorkingArea.Contains(dock.Bounds));
        Input.Text="taslak";
        bar.PerformClick();
        Check("hide bar keeps only the character and the draft",stage.Star.Visible && !m.Button.Visible && !t.Button.Visible &&
            !dock.Visible && !Get<Sprite>("plate").Visible && !Moving && Input.Text=="taslak" && bar.Text=="Barı göster");
        bar.PerformClick();
        Check("show bar restores tray and draft indicator",t.Button.Visible && m.Button.Visible && t.Button.Text.Contains("Taslağı"));
        Input.Clear();
        TrayPress(m,1);
        bar.PerformClick();
        Pause(SystemInformation.DoubleClickTime+100);
        Check("hiding cancels a pending microphone click",!Listening && SilentCapture.Starts==0);
        bar.PerformClick();
        TrayPress(m,1);TrayPress(m,2);
        Check("double tray press starts manual capture",Until(()=>Listening && Get<string>("voiceLabel")=="Dinliyorum…",3000));
        Check("tray microphone does not open the editor",!dock.Visible && !Moving && m.Button.Text.Contains("Dinliyorum"));
        bar.PerformClick();
        Check("bar hide stops actual capture lifecycle",!Listening && Until(()=>SilentCapture.Live==0,3000));
        bar.PerformClick();
        TrayPress(m,1);
        Check("single tray press starts wake mode",Until(()=>Listening && (Get<string>("voiceLabel")??"").StartsWith("Hazır ("),3000));
        TrayPress(m,1);
        Check("tray stop ends wake mode",!Listening && Until(()=>SilentCapture.Live==0,3000));
        using(var process=Process.GetCurrentProcess())
        {
            int gdi=GetGuiResources(process.Handle,0),user=GetGuiResources(process.Handle,1);
            for(int i=0;i<48;i++) { Input.Text="x"; Input.Clear(); }
            Check("96 tray icon changes release native handles",GetGuiResources(process.Handle,0)<=gdi+2 &&
                GetGuiResources(process.Handle,1)<=user+2);
        }
        TrayPress(t,1);
        bar.PerformClick();
        Check("hiding during the tray transition stops the animation and keeps the hero",
            !Moving && !dock.Visible && stage.Star.Visible && !t.Button.Visible && !m.Button.Visible && Get<Sprite>("tube")==null);
        bar.PerformClick();
        Get<ToolStripMenuItem>("desktopItem").PerformClick();
        Check("switch to desktop removes notification controls",IsCompact && !m.Button.Visible && !t.Button.Visible &&
            !Mic.Window.TopMost && !Text.Window.TopMost);
        pin.PerformClick();
        Check("repin updates hero, existing cast and both buttons",Pinned(stage.Star) && Pinned(Mic.Window) &&
            Pinned(Text.Window) && actors.Where(a=>a!=null).All(a=>a.TopMost));
        string prefs=Path.Combine(Path.GetDirectoryName(Get<string>("settings")),"display.txt");
        Check("placement and pin preferences saved",File.ReadAllLines(prefs).SequenceEqual(new[]{"desktop","visible","pinned"}));
        SilentCapture.Starts=0;
    }

    static void Body()
    {
        VerifyMonitorLayouts();
        VerifySurfaceSizing();
        VerifyTray();
        Check("starts compact with the bar hidden",Until(()=>IsCompact,2000));
        Pause(120);

        Rectangle a=Mic.Window.Bounds,b=Text.Window.Bounds;
        Check("round buttons are equal squares with a gap",a.Size==b.Size && a.Width==a.Height && b.Left-a.Right>=8 && a.Top==b.Top);
        Check("pair is centered under the character",Math.Abs((a.Left+b.Right)/2-(dock.Left+dock.Width/2))<=1);
        int cy=a.Top+a.Height/2;
        Check("disc centers take the mouse",WindowFromPoint(new Point(a.Left+a.Width/2,cy))==Mic.Window.Handle &&
            WindowFromPoint(new Point(b.Left+b.Width/2,cy))==Text.Window.Handle);
        int misses=0,wrong=0;
        double r=a.Width/2.0;
        for(int y=0;y<a.Height;y++) for(int x=0;x<a.Width;x++)
        {
            double d=Math.Sqrt((x+.5-r)*(x+.5-r)+(y+.5-r)*(y+.5-r));
            bool hit=WindowFromPoint(new Point(a.Left+x,a.Top+y))==Mic.Window.Handle;
            if(d<r-1.5 && !hit) misses++;
            if(d>r+1 && hit) wrong++;
        }
        Check("hitbox follows the circle ("+misses+" holes, "+wrong+" outside)",misses==0 && wrong==0);
        var gap=WindowFromPoint(new Point((a.Right+b.Left)/2,cy)); Check("gap passes through",!Application.OpenForms.Cast<Form>().Any(f=>f.Visible && f.Handle==gap));
        SendMessage(Mic.Window.Handle,0x201,(IntPtr)1,IntPtr.Zero);SendMessage(Mic.Window.Handle,0x202,IntPtr.Zero,IntPtr.Zero);
        Check("corner press does nothing",!Listening && !Get<System.Windows.Forms.Timer>("taps").Enabled);

        // Microphone from compact mode.
        Click(Mic.Window);
        Check("first tap waits for a second",!Listening && Get<System.Windows.Forms.Timer>("taps").Enabled);
        Check("single tap starts warm mode",Until(()=>Listening && (Get<string>("voiceLabel")??"").StartsWith("Hazır ("),3000));
        Check("warm mode keeps the bar hidden",IsCompact);
        Pause(60);
        Click(Mic.Window);
        Check("X cancels and releases capture",!Listening && Until(()=>SilentCapture.Live==0,3000) && IsCompact);
        Pause(700);
        Check("cancel does not restart the microphone",!Listening && SilentCapture.Starts==1);

        Click(Mic.Window);Click(Mic.Window);
        Check("double tap starts at once",Listening && Until(()=>Get<string>("voiceLabel")=="Dinliyorum…" && SilentCapture.Sink!=null,3000));
        Check("status caption is visible",IsCompact && Get<Sprite>("caption").Visible);
        Pause(60);
        Tone(false,12);Tone(true,20);Tone(false,40);
        Check("dictation lands in the draft",Until(()=>Input.Text=="GitHub'a push et" && !Listening,5000));
        Check("draft stays compact and unsent",IsCompact && !Get<bool>("sending"));
        Check("draft is announced",Text.Window.AccessibleName=="Taslağı gözden geçir" && Get<Sprite>("caption").Visible);
        Pause(60);
        Console.WriteLine("     cursor over microphone {0}, hover {1}",Mic.Window.Bounds.Contains(Cursor.Position),
            typeof(Orb).GetField("hot",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(Mic));

        // CRT transition, forward, reversed and settled.
        Click(Text.Window);
        Check("transition hides buttons and bar",Moving && !Mic.Window.Visible && !Text.Window.Visible && dock.Opacity==0);
        Check("typing is directed to the editor during opening",Input.Focused);
        SendMessage(Input.Handle,0x102,(IntPtr)'!',IntPtr.Zero);
        Check("opening keystroke retained",Input.Text.EndsWith("!"));
        Input.Text=Input.Text.TrimEnd('!');
        var tube=Get<Sprite>("tube");
        double last=-1;int frames=0;bool ordered=true;
        var clock=Stopwatch.StartNew();
        while(Moving && clock.ElapsedMilliseconds<3000)
        {
            Application.DoEvents();
            double p=Get<double>("phase");
            if(!Moving || p==last) { Thread.Sleep(1);continue; }
            ordered&=p>last;last=p;frames++;
        }
        Check("opening runs forward ("+frames+" frames, "+clock.ElapsedMilliseconds+" ms)",ordered && frames>8 && IsOpen);
        Check("transition window is gone",tube.IsDisposed && Get<Bitmap>("canvas")==null);
        Pause(80);
        Check("bar has its normal width",dock.Width==Math.Max(270,(int)(266*Get<float>("dpi"))));
        Check("only one text field and no other text window",dock.Controls.OfType<TextBox>().Count()==1 &&
            Application.OpenForms.Cast<Form>().Where(f=>f!=dock).All(f=>!f.Controls.OfType<TextBoxBase>().Any()));
        Check("bar has keyboard focus",Input.Focused);

        Key(Input,Keys.Escape);
        Check("Escape starts closing",Until(()=>Moving && !dock.Visible,1000));
        Until(()=>Get<double>("phase")<330,2000);
        Pause(20);
        if(Moving) { Thread.Sleep(320);double at=Get<double>("phase");Click(Get<Sprite>("tube"));Check("click reverses in place",Get<bool>("open") && Math.Abs(Get<double>("phase")-at)<60); }
        Check("reversed transition ends open",Until(()=>IsOpen,3000));
        Key(Input,Keys.Escape);
        Check("Escape returns to compact",Until(()=>IsCompact,3000));
        Check("draft survives closing",Input.Text=="GitHub'a push et");
        Click(Text.Window);Click(Get<Sprite>("tube"));
        Check("double click on T still opens",Until(()=>IsOpen,3000));

        // Send safeguards. The launcher path does not exist, so nothing can leave this process.
        Shut();Open();
        Check("review time starts after opening",Get<Stopwatch>("protect").ElapsedMilliseconds<200);
        Key(Input,Keys.Enter);
        Check("early Enter is held for review",!Get<bool>("sending") && Input.Text.Length>0 && Get<string>("notice")=="Yeni metni gözden geçir");
        Pause(800);Key(Input,Keys.Enter);
        Check("failed send restores the draft",Until(()=>!Get<bool>("sending") && Input.Text=="GitHub'a push et" && !string.IsNullOrEmpty(Get<string>("notice")),4000));
        // Only our test stub is reachable. Exercise the real Enter and button routes.
        string sandbox=Path.GetDirectoryName(Get<string>("settings"));
        string calls=Path.Combine(sandbox,"calls");
        File.WriteAllText(Path.Combine(sandbox,"missing.cmd"),
            "@echo off\r\nmore >nul\r\necho %*>>\"%~dp0calls\"\r\necho {\"threadId\":\"stub\"}\r\n");
        Pause(800);
        Key(Input,Keys.Enter);
        Check("approved dictation starts a new chat",Until(()=>!Get<bool>("sending") && Input.TextLength==0,4000));
        Input.Text="typed";
        Click(Get<Button>("send"));
        Check("typed draft starts another chat",Until(()=>!Get<bool>("sending") && Input.TextLength==0,4000));
        Check("both approvals use new Sonnet High threads",File.ReadAllLines(calls).SequenceEqual(
            new[]{T3Bridge.StartArguments,T3Bridge.StartArguments}));
        Shut();

        // A click after speaking keeps the recording instead of throwing it away.
        Input.Clear();
        Click(Mic.Window);Click(Mic.Window);
        Until(()=>Get<string>("voiceLabel")=="Dinliyorum…" && SilentCapture.Sink!=null,3000);
        Pause(60);
        Tone(false,12);Tone(true,20);Pause(120);
        Check("a short pause does not end the recording",Listening && Input.TextLength==0);
        Click(Mic.Window);
        Tone(false,1);
        Check("click after speech transcribes it",Until(()=>Input.Text=="GitHub'a push et" && !Listening,3000));
        Check("finished recording releases the microphone",Until(()=>SilentCapture.Live==0,3000));

        // T keeps a running session, X ends it from either view.
        Click(Mic.Window);Click(Mic.Window);
        Until(()=>Get<string>("voiceLabel")=="Dinliyorum…",3000);
        Open();Pause(60);
        Check("microphone continues in the bar",Listening && Get<Button>("mic").Text==Style.CrossGlyph);
        Click(Get<Button>("mic"));
        Check("X in the bar stops it",!Listening && Until(()=>SilentCapture.Live==0,3000));
        Input.Clear();

        Click(Get<Button>("mic"));Click(Get<Button>("mic"));
        Check("starting dictation from the bar collapses it",Until(()=>Listening && IsCompact,3000));
        Open();Key(Input,Keys.Escape);
        Check("Escape cancels the microphone and closes the bar",Until(()=>!Listening && IsCompact && SilentCapture.Live==0,3000));
        Open();

        // Hide, move and edges.
        var hide=typeof(Dock).GetMethod("SetHidden",BindingFlags.NonPublic|BindingFlags.Instance);
        var move=typeof(Dock).GetMethod("Reposition",BindingFlags.NonPublic|BindingFlags.Instance);
        Click(Get<Button>("type"));
        hide.Invoke(dock,new object[]{true});
        Check("hide during a transition leaves nothing on screen",!Moving && Application.OpenForms.Cast<Form>().All(f=>!f.Visible));
        hide.Invoke(dock,new object[]{false});
        Check("show returns to the requested view",IsCompact);
        var area=Screen.PrimaryScreen.WorkingArea;
        var home=dock.Location;
        foreach(var p in new[]{new Point(-5000,-5000),new Point(area.Right+4000,area.Bottom+4000),new Point(area.Left,area.Bottom)})
        {
            move.Invoke(dock,new object[]{p});
            Get<System.Windows.Forms.Timer>("fade").Stop();
            typeof(Dock).GetMethod("Badge",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(dock,new object[]{"Uzun bir durum bilgisi ekranın kenarında da okunabilir kalmalı"});
            Rectangle screen=Screen.FromControl(dock).WorkingArea;
            Check("everything stays on screen at "+dock.Location,screen.Contains(Mic.Window.Bounds) && screen.Contains(Text.Window.Bounds) &&
                screen.Contains(Get<Sprite>("caption").Bounds) && !Get<Sprite>("caption").Bounds.IntersectsWith(Mic.Window.Bounds) &&
                !Get<Sprite>("caption").Bounds.IntersectsWith(Text.Window.Bounds));
        }
        move.Invoke(dock,new object[]{home});Pause(60);

        var rest=Get<ContextMenuStrip>("menu").Items.OfType<ToolStripMenuItem>().Single(i=>i.Text=="Dinlen");
        Check("rest menu is Otur, Düşün, Uyu",rest.DropDownItems.Cast<ToolStripItem>().Select(i=>i.Text).SequenceEqual(new[]{"Otur","Düşün","Uyu"}));
        Check("buttons share the character menu",Mic.Window.ContextMenuStrip==Get<ContextMenuStrip>("menu") && Text.Window.ContextMenuStrip==Mic.Window.ContextMenuStrip);

        // Leaks and idle cost.
        using(var me=Process.GetCurrentProcess())
        {
            Action round=()=> { Click(Text.Window);Until(()=>IsOpen,3000);Click(Get<Button>("type"));Until(()=>IsCompact,3000); };
            round();round();
            int gdi=GetGuiResources(me.Handle,0),user=GetGuiResources(me.Handle,1);
            for(int i=0;i<12;i++) round();
            int gdi2=GetGuiResources(me.Handle,0),user2=GetGuiResources(me.Handle,1);
            Check("12 round trips keep GDI "+gdi+" -> "+gdi2+", USER "+user+" -> "+user2,gdi2<=gdi+3 && user2<=user+3);
            Check("captions expire",Until(()=>!Get<System.Windows.Forms.Timer>("fade").Enabled && !Get<Sprite>("caption").Visible,8000));
            SceneCycles(me);
            Check("no HUD timer runs at rest",!Moving && !Get<System.Windows.Forms.Timer>("taps").Enabled);
            me.Refresh();var cpu=me.TotalProcessorTime;
            var span=Stopwatch.StartNew();
            while(span.ElapsedMilliseconds<4000) { Application.DoEvents();Thread.Sleep(50); }
            me.Refresh();
            Console.WriteLine("     idle CPU over 4 s: {0:0} ms",(me.TotalProcessorTime-cpu).TotalMilliseconds);
        }
    }

    // Run window tests on an unshown desktop, without switching the user's desktop.
    static int Main()
    {
        IntPtr desk=CreateDesktop("ChibiTests"+Guid.NewGuid().ToString("N"),IntPtr.Zero,IntPtr.Zero,0,0x00cf,IntPtr.Zero);
        if(desk==IntPtr.Zero) return 3;
        int result=4;
        try
        {
            var thread=new Thread(new ThreadStart(delegate {
                if(SetThreadDesktop(desk)) result=Run();
                else Console.WriteLine("Desktop initialization failed "+Marshal.GetLastWin32Error());
            }));
            thread.Start(); thread.Join();
        }
        finally { CloseDesktop(desk); }
        return result;
    }

    static int Run()
    {
        Console.OutputEncoding=System.Text.Encoding.UTF8;
        bool first;
        using(var gate=new Mutex(true,@"Local\ChibiAssistant.Desktop",out first))
        {
            if(!first) { Console.WriteLine("SKIPPED: desktop already in use");return 2; }
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string folder=Path.Combine(Path.GetTempPath(),"chibi-hud-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string destination=Path.Combine(folder,"destination.txt");
            File.WriteAllLines(destination,new[]{"offline-test","Deneme"});
            File.WriteAllText(Path.Combine(folder,"engine.txt"),"agy");
            Dictation.UseAgy=true;
            using(var watchdog=new System.Threading.Timer(o=>{Console.WriteLine("FAILED: timed out");Environment.Exit(9);},null,120000,-1))
            try
            {
                var timing=VoiceTimingOptions.Default;
                timing.EndSilenceMs=400;timing.ManualEndSilenceMs=1200;
                var session=new VoiceSession(null,()=>new SilentCapture(),(pcm,text,stop)=>"GitHub'a push et",()=>new Deaf(),timing);
                var link=new T3Bridge(Path.Combine(folder,"missing.cmd"));
                link.ProjectFolders[0]=Directory.CreateDirectory(Path.Combine(folder,"scratch")).FullName;
                string projects=Path.Combine(folder,"projects.txt");
                File.WriteAllLines(projects,new[]{folder,folder.ToUpperInvariant(),"relative",@"\\server\share",""});
                dock=new Dock(session,link,destination);
                Check("old destination cannot silently receive a new draft", Get<string>("target")==null &&
                    Get<string>("newFolder")==link.ProjectFolders[0]);
                Check("only unique local projects restored",link.ProjectFolders.Count==2 && link.ProjectFolders[1]==folder);
                string another=Path.Combine(folder,"ikinci proje");
                dock.RememberFolder(another);
                dock.RememberFolder(another);
                var saved=File.ReadAllLines(projects);
                Check("local projects persist separately from the target",saved.Length==2 && saved[0]==folder &&
                    saved[1]==another && File.ReadAllLines(destination)[0]=="offline-test");
                var start=new System.Windows.Forms.Timer {Interval=50};
                start.Tick+=delegate {
                    start.Dispose();
                    try { Body(); } catch(Exception ex) { failure=ex; }
                    dock.Close();
                };
                start.Start();
                Application.Run(dock);
                if(failure==null)
                {
                    Check("closing from compact disposes every window",dock.IsDisposed && Application.OpenForms.Count==0 && Mic.Window.IsDisposed);
                    Check("microphone is released",SilentCapture.Live==0);
                }
            }
            catch(Exception ex) { failure=failure ?? ex; }
            finally { Directory.Delete(folder,true); }
        }
        if(failure!=null) { Console.WriteLine(failure);return 1; }
        Console.WriteLine("ALL PASSED, "+checks+" checks");
        return 0;
    }
}
