using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Chibi
{
    internal sealed class Theatre : IDisposable
    {
        readonly Timer animation=new Timer { Interval=16 };
        readonly Timer idle=new Timer();
        readonly Timer blink=new Timer();
        readonly Timer settle=new Timer();
        readonly Stopwatch clock=new Stopwatch();
        readonly Random dice=new Random();
        readonly Sprite[] actors=new Sprite[8];
        readonly Scenes scenes;
        readonly Action<bool> busy;
        Art art;
        Puppet puppet;
        bool articulated;
        int mask, lastReaction=-1, lastSpecial=-1, costume;
        bool closedEyes, paused, automatic;
        public Point Home;
        public int Height=148;
        public Cel Rest { get; private set; }
        public Sprite Star { get { return actors[0]; } }
        public bool Playing { get { return animation.Enabled; } }
        public string Pack { get; private set; }

        public Theatre(string folder, Action<bool> busy)
        {
            this.busy=busy;
            actors[0]=new Sprite(false);
            scenes=new Scenes(DrawActor);
            Load(folder);
            animation.Tick+=delegate { Frame(); };
            idle.Tick+=delegate {
                int choice=Pick((int)Scene.Ball,Scenes.Names.Length,ref lastSpecial);
                Play((Scene)choice,true);
            };
            settle.Tick+=delegate {
                if(Rest==Cel.Stand) Rest=Cel.Sit;
                else if(Rest==Cel.Sit) Rest=dice.Next(2)==0 ? Cel.Think : Cel.Sleep;
                else Rest=Rest==Cel.Sleep ? Cel.Think : Cel.Sleep;
                Still();
                settle.Interval=dice.Next(55000,105000);
            };
            blink.Tick+=delegate {
                if(Rest!=Cel.Stand || paused) {blink.Stop(); return;}
                closedEyes=!closedEyes;
                DrawActor(0,closedEyes ? Cel.Blink : Cel.Stand,0,0,1,false);
                blink.Interval=closedEyes ? 145 : dice.Next(4200,9500);
            };
        }

        public void Load(string folder)
        {
            var next=new Art(folder);
            try { next.Validate(); }
            catch { next.Dispose(); throw; }
            if(puppet!=null) {puppet.Dispose();puppet=null;}
            articulated=string.Equals(folder,Path.Combine(Art.Root,"Mavi"),StringComparison.OrdinalIgnoreCase);
            if(art!=null) art.Dispose();
            art=next;
            Pack=folder;
        }

        int Pick(int first,int count,ref int prev)
        {
            int n;
            do {n=dice.Next(first,count);} while(n==prev);
            prev=n;
            return n;
        }

        public void React()
        {
            Rest=Cel.Stand;
            if(Playing && (scenes.Current==Scene.Giggle || scenes.Current==Scene.Tickle)) Play(Scene.Tickle);
            else Play((Scene)Pick(0,(int)Scene.Dragon,ref lastReaction));
        }

        void StopTimers() { animation.Stop(); idle.Stop(); settle.Stop(); blink.Stop(); }
        public void Pause(bool value)
        {
            paused=value;
            StopTimers();
            if(value) { HideUnused(0); busy(false); }
            else Reset();
        }

        public void Activity()
        {
            if(paused || Playing) return;
            idle.Stop();
            idle.Interval=dice.Next(180000,300001);
            idle.Start();
        }

        public void MoveTo(Point point)
        {
            Home=point;
            if(paused) return;
            if(Playing || Rest!=Cel.Stand) Reset();
            else DrawActor(0,closedEyes ? Cel.Blink : Cel.Stand,0,0,1,false);
        }

        public void Reset() { Schedule(Cel.Stand,false); }

        void Schedule(Cel rest,bool cooldown)
        {
            StopTimers();
            if(paused) return;
            Rest=rest;
            HideUnused(1);
            Still();
            busy(false);
            idle.Interval=cooldown ? dice.Next(360000,660001) : dice.Next(180000,300001);
            settle.Interval=dice.Next(65000,100001);
            idle.Start(); settle.Start();
        }

        public void Pose(Cel cel)
        {
            Schedule(cel,false); settle.Stop();
        }

        void Still()
        {
            closedEyes=false;
            blink.Stop();
            if(Rest==Cel.Stand) { blink.Interval=dice.Next(4200,9500); blink.Start(); }
            DrawActor(0,Rest,0,0,Rest==Cel.Stand ? 1 : .88,false);
        }

        public void Play(Scene which,bool fromIdle=false)
        {
            if(paused) return;
            automatic=fromIdle;
            StopTimers();
            if(which==Scene.Duel && !art.HasRival) which=Scene.Clockwork;
            scenes.Current=which;
            scenes.Rest=which==Scene.Dragon || which==Scene.Courier || which==Scene.Arcade || which==Scene.Kitten ? Rest : Cel.Stand;
            if(which==Scene.Duel) scenes.Style=costume++%4;
            var area=Screen.FromPoint(Home).WorkingArea;
            scenes.Left=(double)(Home.X-area.Left)/Height;
            scenes.Right=(double)(area.Right-Home.X)/Height;
            busy(true);
            clock.Restart();
            animation.Start(); Frame();
        }
        void Frame()
        {
            mask=0;
            if(scenes.Play(clock.Elapsed.TotalSeconds)) { HideUnused(mask); return; }
            var pose=scenes.Current==Scene.Axii ? Cel.Sleep : !automatic ? Cel.Stand : dice.Next(2)==0 ? Cel.Sit : Cel.Think;
            Schedule(pose,automatic);
        }
        void DrawActor(int index,Cel cel,double x,double up,double size,bool flip)
        {
            mask|=1<<index;
            if(actors[index]==null) actors[index]=new Sprite(true);
            bool rig=articulated && Playing && index==0 && (cel==Cel.Wave || cel==Cel.Jump ||
                cel==Cel.Laugh || cel==Cel.Run || cel==Cel.Stride || cel==Cel.Stand || cel==Cel.Blink);
            double t=clock.Elapsed.TotalSeconds;
            if(rig && puppet==null) puppet=new Puppet(art);
            var image=rig ? puppet.Sample(cel,t) : art[cel];
            actors[index].Place(image,Home.X+(int)(Height*x),Home.Y-(int)(Height*up),
                (int)(Height*size),flip,rig || cel==Cel.Ball,cel==Cel.Ball ? t*330 : 0);
        }

        void HideUnused(int bits)
        {
            for(int i=0;i<actors.Length;i++)
                if((bits&(1<<i))==0 && actors[i]!=null && actors[i].Visible) actors[i].Hide();
        }
        public void Dispose()
        {
            StopTimers();
            foreach(var t in new[]{animation,idle,blink,settle}) t.Dispose();
            foreach(var sprite in actors) if(sprite!=null) sprite.Dispose();
            if(puppet!=null) puppet.Dispose();
            art.Dispose();
        }
    }
}
