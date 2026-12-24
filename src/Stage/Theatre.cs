using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Chibi
{
    internal sealed class Theatre : IDisposable
    {
        internal const int FirstAutoMinMs=360000, FirstAutoMaxMs=540000;
        internal const int NextAutoMinMs=720000, NextAutoMaxMs=1080000;
        internal const int RestChangeMinMs=180000, RestChangeMaxMs=300000;
        internal static readonly Cel[] IdlePoses={ Cel.Sit,Cel.Think,Cel.Sleep };
        internal static readonly Scene[] ClickReactions={
            Scene.Wave,Scene.Giggle,Scene.Bounce,Scene.Tickle,Scene.Kiss,Scene.Sulk,Scene.Shy,Scene.Okay
        };

        sealed class ShuffleBag
        {
            readonly Scene[] items;
            int cursor;
            Scene previous;
            bool hasPrevious;

            public ShuffleBag(Scene[] source)
            {
                items=(Scene[])source.Clone();
                cursor=items.Length;
            }

            public Scene Next(Random dice,Scene? avoid)
            {
                if(items.Length==0) return Scene.Wave;
                if(items.Length==1) return items[0];
                if(cursor>=items.Length)
                {
                    for(int i=items.Length-1;i>0;i--)
                    {
                        int j=dice.Next(i+1);
                        Scene tmp=items[i];items[i]=items[j];items[j]=tmp;
                    }
                    if((hasPrevious && items[0]==previous) || (avoid.HasValue && items[0]==avoid.Value))
                    {
                        for(int i=1;i<items.Length;i++)
                        {
                            if((!hasPrevious || items[i]!=previous) && (!avoid.HasValue || items[i]!=avoid.Value))
                            {
                                Scene tmp=items[0];items[0]=items[i];items[i]=tmp;
                                break;
                            }
                        }
                    }
                    cursor=0;
                }
                else if(avoid.HasValue && items[cursor]==avoid.Value)
                {
                    for(int i=cursor+1;i<items.Length;i++)
                    {
                        if(items[i]!=avoid.Value)
                        {
                            Scene tmp=items[cursor];items[cursor]=items[i];items[i]=tmp;
                            break;
                        }
                    }
                }
                Scene choice=items[cursor++];
                previous=choice;
                hasPrevious=true;
                return choice;
            }
        }

        // One system tick (15.6 ms). An interval of 30 lands between ticks and alternates between two and three of them.
        readonly Timer animation=new Timer { Interval=15 };
        readonly Timer release=new Timer { Interval=12000 };
        readonly Timer idle=new Timer();
        readonly Timer settle=new Timer();
        readonly Stopwatch clock=new Stopwatch();
        readonly Random dice=new Random();
        readonly Sprite[] actors=new Sprite[8];
        readonly Scenes scenes;
        readonly Action<bool> busy;
        readonly Draw presenter;
        readonly ShuffleBag clickBag;
        readonly ShuffleBag specialBag;
        Art art;
        Puppet puppet;
        bool articulated;
        int mask, visibleMask, costume;
        int lastIdleWait=-1, lastSettleWait=-1;
        bool paused, automatic, hasPlayedAuto, idleCooldown;
        // The child stays on the hero's head until another scene starts or a resting pose is chosen.
        bool perched;
        public Point Home;
        public int Height=148;
        public Cel Rest { get; private set; }
        public Sprite Star { get { return actors[0]; } }
        internal bool Pinned
        {
            get { return Star.TopMost; }
            set
            {
                foreach(var actor in actors)
                    if(actor!=null) actor.TopMost=value;
            }
        }
        public bool Playing { get { return animation.Enabled; } }
        public string Pack { get; private set; }
        internal int IdleInterval { get { return idle.Interval; } }
        internal int SettleInterval { get { return settle.Interval; } }
        internal Scene CurrentScene { get { return scenes.Current; } }
        internal int VisibleMask { get { return visibleMask; } }
        internal bool Perched { get { return perched; } }
        internal bool Settling { get { return settle.Enabled; } }

        public Theatre(string folder, Action<bool> busy) : this(folder, busy, null) { }

        internal Theatre(string folder, Action<bool> busy, Draw presenter)
        {
            this.busy=busy;
            this.presenter=presenter;
            Rest=Cel.Sit;
            actors[0]=new Sprite(false);
            scenes=new Scenes(DrawActor);
            clickBag=new ShuffleBag(ClickReactions);
            specialBag=new ShuffleBag(BuildAutoSpecials());
            Load(folder);
            release.Tick+=delegate { StepRelease(); };
            animation.Tick+=delegate { Frame(); };
            idle.Tick+=delegate { StepIdle(); };
            settle.Tick+=delegate { StepSettle(); };
        }

        internal void StepRelease()
        {
            release.Stop();
            if(Playing) return;
            if(puppet!=null) { puppet.Dispose(); puppet=null; }
            // Guests that belong to the resting picture keep their window.
            for(int i=1;i<actors.Length;i++)
                if(actors[i]!=null && (visibleMask&(1<<i))==0) {actors[i].Dispose();actors[i]=null;}
            art.Trim(perched && scenes.Mavi ? Scenes.PerchCel : Rest);
        }

        static Scene[] BuildAutoSpecials()
        {
            var all=(Scene[])Enum.GetValues(typeof(Scene));
            var list=new List<Scene>();
            for(int i=0;i<all.Length;i++)
                if(all[i]>=Scene.Ball) list.Add(all[i]);
            return list.ToArray();
        }

        internal static bool IsIdlePose(Cel cel)
        {
            return cel==Cel.Sit || cel==Cel.Think || cel==Cel.Sleep;
        }

        internal static Cel NormalizeIdle(Cel cel)
        {
            return IsIdlePose(cel) ? cel : Cel.Sit;
        }

        public void Load(string folder)
        {
            var next=new Art(folder);
            try { next.Validate(); }
            catch { next.Dispose(); throw; }
            if(puppet!=null) {puppet.Dispose();puppet=null;}
            articulated=string.Equals(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar),Path.Combine(Art.Root,"Mavi"),StringComparison.OrdinalIgnoreCase)
                && next.HasActions && next.Measure(Cel.Stand)==new Size(117,192)
                && next.Measure(Cel.Run).Width>=135 && next.Measure(Cel.Run).Width<=149;
            scenes.FacesLeft=articulated;
            scenes.Mavi=articulated;
            scenes.PixelArt=next.PixelArt;
            if(art!=null) art.Dispose();
            art=next;
            Pack=folder;
        }

        int NextWait(int min,int max,ref int prev)
        {
            int span=max-min;
            int gap=span/4;
            int value=dice.Next(min,max+1);
            if(prev>=min && prev<=max && gap>0)
            {
                for(int i=0;i<16 && Math.Abs(value-prev)<gap;i++)
                    value=dice.Next(min,max+1);
                if(Math.Abs(value-prev)<gap)
                    value=prev-min>=max-prev ? dice.Next(min,prev-gap+1) : dice.Next(prev+gap,max+1);
            }
            prev=value;
            return value;
        }

        internal int NextIdleDelay(bool subsequent)
        {
            return subsequent
                ? NextWait(NextAutoMinMs,NextAutoMaxMs,ref lastIdleWait)
                : NextWait(FirstAutoMinMs,FirstAutoMaxMs,ref lastIdleWait);
        }

        internal int NextRestDelay()
        {
            return NextWait(RestChangeMinMs,RestChangeMaxMs,ref lastSettleWait);
        }

        internal Cel NextIdlePose(Cel current)
        {
            current=NormalizeIdle(current);
            int offset=dice.Next(IdlePoses.Length-1);
            for(int i=0;i<IdlePoses.Length;i++)
            {
                if(IdlePoses[i]==current) continue;
                if(offset==0) return IdlePoses[i];
                offset--;
            }
            return Cel.Sit;
        }

        internal Scene NextClickReaction()
        {
            return clickBag.Next(dice,Playing ? (Scene?)scenes.Current : null);
        }

        internal Scene NextAutoSpecial()
        {
            return specialBag.Next(dice,Playing ? (Scene?)scenes.Current : null);
        }

        internal Cel PostScenePose(Scene finished,bool wasAutomatic)
        {
            if(finished==Scene.Axii) return Cel.Sleep;
            if(wasAutomatic) return NextIdlePose(Rest);
            return dice.Next(2)==0 ? Cel.Sit : Cel.Think;
        }

        public void React()
        {
            if(paused) return;
            Play(NextClickReaction(),false);
        }

        void StopTimers() { animation.Stop(); idle.Stop(); settle.Stop(); }
        public void Pause(bool value)
        {
            paused=value;
            StopTimers();
            if(value) { HideUnused(0); release.Start(); busy(false); }
            else Reset();
        }

        public void Activity()
        {
            if(paused || Playing) return;
            idle.Stop();
            idle.Interval=NextIdleDelay(idleCooldown);
            idle.Start();
        }

        public void MoveTo(Point point)
        {
            Home=point;
            if(paused) return;
            if(Playing) Reset();
            else Still();
        }

        public void Reset()
        {
            hasPlayedAuto=false;
            Schedule(perched ? Rest : Cel.Sit,false);
        }

        void Schedule(Cel rest,bool cooldown)
        {
            StopTimers();
            if(paused) return;
            Rest=NormalizeIdle(rest);
            idleCooldown=cooldown;
            HideUnused(perched ? scenes.PerchMask : 1);
            Still();
            busy(false);
            idle.Interval=NextIdleDelay(cooldown);
            settle.Interval=NextRestDelay();
            idle.Start();
            if(!perched) settle.Start();
            release.Start();
        }

        public void Pose(Cel cel)
        {
            perched=false;
            Schedule(NormalizeIdle(cel),hasPlayedAuto); settle.Stop();
        }

        void Still()
        {
            Rest=NormalizeIdle(Rest);
            if(scenes.PixelArt) UpdateBounds();
            if(perched) { scenes.Perch();return; }
            DrawActor(0,Rest,0,0,.88,scenes.RestFlip(Rest));
        }

        void UpdateBounds()
        {
            var area=Screen.FromPoint(Home).WorkingArea;
            scenes.Left=(double)(Home.X-area.Left)/Height;
            scenes.Right=(double)(area.Right-Home.X)/Height;
        }

        public void Play(Scene which,bool fromIdle=false,int duelStyle=-1)
        {
            if(paused) return;
            automatic=fromIdle;
            perched=false;
            if(fromIdle) hasPlayedAuto=true;
            bool interrupted=Playing;
            StopTimers();
            release.Stop();
            if(interrupted) HideUnused(1);
            if(which==Scene.Duel && !art.HasRival) which=Scene.Clockwork;
            scenes.Current=which;
            scenes.ArrivalPose=interrupted ? Cel.Think : NormalizeIdle(Rest);
            scenes.Rest=interrupted ? Cel.Stand : scenes.ArrivalPose;
            if(which==Scene.Duel)
            {
                scenes.Style=duelStyle>=0 && duelStyle<Scenes.DuelStyles.Length ? duelStyle : costume;
                costume=(scenes.Style+1)%Scenes.DuelStyles.Length;
            }
            UpdateBounds();
            busy(true);
            clock.Restart();
            animation.Start(); Frame();
        }

        internal void StepIdle()
        {
            if(paused) return;
            Play(NextAutoSpecial(),true);
        }

        internal void StepSettle()
        {
            if(paused || Playing || perched) return;
            Rest=NextIdlePose(Rest);
            Still();
            settle.Interval=NextRestDelay();
        }

        internal bool StepFrame(double seconds)
        {
            mask=0;
            if(scenes.Play(seconds)) { HideUnused(mask); return true; }
            perched=scenes.Current==Scene.Hideaway;
            Schedule(perched ? Cel.Think : PostScenePose(scenes.Current,automatic),automatic || hasPlayedAuto);
            return false;
        }

        void Frame() { StepFrame(clock.Elapsed.TotalSeconds); }

        void DrawActor(int index,Cel cel,double x,double up,double size,bool flip)
        {
            mask|=1<<index;
            visibleMask|=1<<index;
            if(presenter!=null) { presenter(index,cel,x,up,size,flip); return; }
            if(actors[index]==null) actors[index]=new Sprite(true) {TopMost=Pinned};
            bool rig=articulated && Playing && index==0 && (cel==Cel.Wave || cel==Cel.Jump ||
                cel==Cel.Laugh || cel==Cel.Run || cel==Cel.Stride || cel==Cel.Stand || cel==Cel.Blink);
            double t=scenes.FrameTime;
            if(rig && puppet==null) puppet=new Puppet(art);
            bool changedLayer=!actors[index].Visible;
            int px=Home.X+(int)(Height*x),py=Home.Y-(int)(Height*up),scale=(int)(Height*size);
            if(rig) actors[index].Pose(puppet,cel,t,px,py,scale,flip);
            else if(art.PixelArt && cel==Cel.Wave && art.Measure(cel)==PixelWave.FrameSize)
                actors[index].Wave(art[cel],px,py,scale,flip,t);
            else actors[index].Place(art[cel],px,py,scale,flip,false,Scenes.Spin(cel,t),art.PixelArt && cel<Cel.Dragon);
            if(!changedLayer) return;
            if(!Pinned) { StackUnpinned(index);return; }
            if(index==0) return;
            int layer=Scenes.Layer(scenes.Current,index);
            if(layer>0) actors[index].BringToFront();
            else if(layer<0 && Star.Visible) Star.BringToFront();
        }

        // Showing a non-activating window can still put it above the user's active app.
        // Rebuild the cast immediately behind a previously visible actor, never at HWND_TOP.
        void StackUnpinned(int added)
        {
            Sprite anchor=null;
            for(int i=0;i<actors.Length;i++)
                if(i!=added && actors[i]!=null && actors[i].Visible) { anchor=actors[i];break; }
            if(anchor==null) return;
            Sprite previous=null;
            for(int layer=1;layer>=-1;layer--)
            for(int i=actors.Length-1;i>=0;i--)
            {
                var sprite=actors[i];
                if(sprite==null || !sprite.Visible || (i==0 ? 0 : Scenes.Layer(scenes.Current,i))!=layer) continue;
                if(previous!=null) sprite.Behind(previous);
                else if(sprite!=anchor) sprite.Behind(anchor);
                previous=sprite;
            }
        }

        void HideUnused(int bits)
        {
            visibleMask&=bits;
            if(presenter!=null) return;
            for(int i=0;i<actors.Length;i++)
                if((bits&(1<<i))==0 && actors[i]!=null && actors[i].Visible) actors[i].Hide();
        }

        public void Dispose()
        {
            StopTimers();
            foreach(var t in new[]{animation,idle,settle,release}) t.Dispose();
            foreach(var sprite in actors) if(sprite!=null) sprite.Dispose();
            if(puppet!=null) puppet.Dispose();
            art.Dispose();
        }
    }
}
