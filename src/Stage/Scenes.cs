using System;

namespace Chibi
{
    internal enum Scene
    {
        Wave, Giggle, Bounce, Tickle, Kiss, Sulk, Shy, Okay, Ball, Kitten, Error,
        Dragon, Doors, Wardrobe, Courier, Duel, Arcade, Clockwork, Aard, Igni, Quen, Yrden, Axii,
        Pizza, Rabbit, Raven, Mail, Reunion, Hideaway, Roll
    }

    internal delegate void Draw(int actor, Cel cel, double x, double up, double size, bool flip);

    // Positions and sizes are measured in standing character heights, relative to the feet.
    internal sealed partial class Scenes
    {
        public static readonly string[] Names = { "Selam", "Kahkaha", "Zıpla", "Gıdıkla", "Öpücük",
            "Küs", "Utan", "Tamam!", "Top sektir", "Kedi misafiri", "Sistem hatası", "Ejderha nöbeti", "Kapı labirenti",
            "Sihirli gardırop", "Neon çiçek", "Dante ile düello", "Piksel kaçağı", "Saatçi ile düello",
            "Aard · Rüzgâr", "Igni · Şeker molası", "Quen · Savunma", "Yrden · Tuzak", "Axii · Uyku",
            "Dante ile pizza molası", "Tarçın · Zıplama dersi", "Çark · Kurmalı kuzgun", "Kum tilkisi · Mektup",
            "Nel · Kucaklaşma", "Küçük Nel · Saklambaç", "Mango · Yuvarlanan pangolin" };
        readonly Draw show;
        public double Left, Right;
        public int Style;
        public Cel Rest;
        public Cel ArrivalPose=Cel.Sit;
        public double FrameTime { get; private set; }
        // Set for the pack whose relaxed poses are drawn looking left. Sword and spell poses look right in every pack.
        public bool FacesLeft;
        public bool Mavi;
        public bool PixelArt;
        bool still;
        public Scene Current;
        public Scenes(Draw draw) { show=draw; }

        static double Unit(double value) { return Math.Min(1,Math.Max(0,value)); }
        static double Ease(double x) { x=Unit(x); return x*x*(3-2*x); }
        static double Arc(double x) { x=Unit(x); return 4*x*(1-x); }
        static double Mix(double a,double b,double t) { return a+(b-a)*Unit(t); }
        static bool Beat(double t,double speed) { return ((int)(t*speed)&1)==0; }
        static Cel Run(double t) { return Beat(t,9) ? Cel.Run : Cel.Stride; }
        double Side { get { return Right>=Left ? 1 : -1; } }
        internal bool RestFlip(Cel cel) { return PixelArt && ((Side<0)!=(cel==Cel.Sleep)); }
        double NearEdge { get { return Math.Min(Left,Right); } }
        double Backstep(double amount) { return Math.Min(amount,Math.Max(0,NearEdge-.5)); }
        Cel Waking(double t,double duration)
        {
            if(t<duration*.62) { still=true;return ArrivalPose; }
            return ArrivalPose==Cel.Sleep && t<duration*.88 ? Cel.Yawn : Cel.Think;
        }
        void Hero(Cel cel,double x=0,double y=0,bool flip=false,double size=1)
        {
            double factor=cel==Cel.Sleep || cel==Cel.Sit || cel==Cel.Think || cel==Cel.Yawn ? .88 :
                cel==Cel.Crouch ? .9 : 1;
            // A resting pose stays exactly as it was until the character reacts.
            show(0,cel,x,y,size*factor,still ? RestFlip(cel) : Look(cel,flip));
            still=false;
        }

        // Scenes ask for a direction, true meaning left. This turns it into a mirror flag for the drawn pose.
        bool Look(Cel cel,bool left)
        {
            // Chase choreography passes a mirror flag for left-facing running sprites.
            if(PixelArt)
            {
                if(cel==Cel.Run || cel==Cel.Stride || cel==Cel.Walk) return !left;
                if(Current<Scene.Ball || Current==Scene.Doors || Current==Scene.Error || cel==Cel.Sleep)
                    return RestFlip(cel);
                if(cel==Cel.Pant) return !left;
            }
            bool company=Current==Scene.Kiss || Current>=Scene.Ball && Current!=Scene.Error && Current!=Scene.Doors;
            if(!FacesLeft || !company) return left;
            switch(cel)
            {
                case Cel.Guard: case Cel.Strike: case Cel.Block: case Cel.Win:
                case Cel.Magic: case Cel.Wizard: case Cel.Kick:
                // Running poses already receive a mirror flag, and sleep keeps its resting side.
                case Cel.Run: case Cel.Stride: case Cel.Walk: case Cel.Pant: case Cel.Sleep:
                    return left;
                default: return !left;
            }
        }

        // Guests swell in and shrink out while moving, so nobody appears or vanishes on a single frame.
        static double Enter(double t) { return Math.Max(.06,Ease(t/.42)); }
        static double Leave(double u) { return Math.Max(.06,1-Ease((u-.6)/.4)); }
        static double Dash(double u) { u=Unit(u); return u*u*(1.7-.7*u); }
        static double Hop(double t,double start,double length,double height) { return height*Arc((t-start)/length); }
        // Back to the resting pose, on its resting side, before the scene ends.
        void Settle() { still=true;Hero(Cel.Sit); }

        // Packed cels share one longest edge, which shrinks wide poses. These are the drawn sizes in each sheet.
        static readonly double[][] Natural={
            new[]{1,1.25,1.08,1.23,1.24,1.23,1.16,1.23},
            new[]{1,1.08,1.08,.96,.96,1.09,1.05,.87},
            new[]{1,1.08,1.28,1.19,1.17,1.24,1.09,1.05},
            new[]{1,1.04,1.13,1.09,1.09,1.15,1.10,1.06}
        };
        static double Scale(Cel cel)
        {
            int pose=(int)cel-(int)Cel.Drake;
            return pose>=0 && pose<32 ? Natural[pose/8][pose%8] : 1;
        }
        void Guest(Cel cel,double x,double y=0,double size=.85,bool flip=false)
        { show(1,cel,x,y,size*Scale(cel),flip); }

        public bool Play(double t)
        {
            // Guests arrive before the sleeper wakes. The following scene starts from that pose.
            FrameTime=t;
            still=false;
            if (Rest!=Cel.Stand && (Current==Scene.Dragon || Current==Scene.Courier ||
                Current==Scene.Arcade || Current==Scene.Kitten || Current==Scene.Rabbit || Current==Scene.Raven))
            {
                double delay=Rest==Cel.Sleep ? 2.4 : 1.1;
                if (t<delay)
                {
                    double s=Side, arrive=Ease(t/.94), lift=(1-arrive)*Math.Abs(Math.Sin(11*t));
                    double grow=Enter(t), hop=t/.47-Math.Floor(t/.47);
                    if (Current==Scene.Dragon) Guest(At(Cel.Drake,t<.86 ? 4+(int)(t*9)%4 : t<1 ? 0 : 1),s*Mix(2.6,1.03,arrive),
                        t<.86 ? .055*Math.Abs(Math.Sin(11*t)) : 0,.8*grow,s<0);
                    else if(Current==Scene.Kitten) Guest(At(Cel.Kit,t<.84 ? (Beat(t,8) ? 2 : 3) : 0),s*Mix(2.1,.95,arrive),
                        t<.84 ? .03*Math.Abs(Math.Sin(12*t)) : 0,.49*grow,s<0);
                    else if(Current==Scene.Rabbit) Guest(At(Cel.Hare,t>=.94 ? 0 : hop<.25 ? 4 : hop<.75 ? 5 : 6),s*Mix(2.1,.93,arrive),
                        t<.94 ? .26*Arc(hop) : 0,.56*grow,s<0);
                    else if(Current==Scene.Raven) Guest(At(Cel.Raven,t<.8 ? 4+(int)(t*10)%3 : t<1 ? 7 : 0),s*Mix(2.4,.93,arrive),
                        .8*(1-arrive),.59*grow,s<0);
                    else if(Current==Scene.Courier) Guest(Cel.Courier,s*Mix(2.3,.92,arrive),.06*lift,grow,s<0);
                    else if(Current==Scene.Arcade) Guest(Cel.Ghost,s*Mix(1.7,.72,arrive),.58+.22*lift,.46*grow,s<0);
                    still=t<delay*.62;
                    Hero(t<delay*.62 ? Rest : Rest==Cel.Sleep && t<delay*.87 ? Cel.Yawn : Cel.Think,
                        0,0,t>=delay*.62 && s<0);
                    return true;
                }
                t-=delay;
                FrameTime=t;
            }
            switch(Current)
            {
                case Scene.Dragon: return Chase(t);
                case Scene.Doors: return Doors(t);
                case Scene.Wardrobe: return Mirror(t);
                case Scene.Kitten: return Kitten(t);
                case Scene.Ball: return Ball(t);
                case Scene.Duel: return Duel(t);
                case Scene.Clockwork: return Spar(t);
                case Scene.Pizza: return Pizza(t);
                case Scene.Rabbit: return RabbitLesson(t);
                case Scene.Raven: return ClockBird(t);
                case Scene.Mail: return Mail(t);
                case Scene.Reunion: return Reunion(t);
                case Scene.Hideaway: return Hideaway(t);
                case Scene.Roll: return Roll(t);
                case Scene.Courier: return Visit(t);
                case Scene.Arcade: case Scene.Error: return Crash(t);
                default: return Current>=Scene.Aard && Current<=Scene.Axii ? Signs(t) : React(t);
            }
        }

        // One click plays one expression with both feet planted. Life comes from a springy start and slow breathing.
        bool React(double t)
        {
            double spring=1+.07*Math.Exp(-6*t)*Math.Sin(18*t), breath=1+.012*Math.Sin(5*t);
            switch(Current)
            {
                case Scene.Bounce:
                    // Dip, one jump with real weight, then a landing that sinks and recovers.
                    const double Off=.32, Air=.64;
                    double land=t-Off-Air;
                    Hero(t>=Off && land<0 ? Cel.Jump : Cel.Crouch,0,.72*Arc((t-Off)/Air),false,
                        t<Off ? 1-.07*Ease(t/Off) : land<0 ? 1 : 1-.1*Math.Exp(-5*land)*Math.Cos(13*land));
                    return t<1.68;
                case Scene.Giggle:
                    Hero(Cel.Laugh,0,0,false,spring);
                    return t<2.1;
                case Scene.Tickle:
                    Hero(Cel.Laugh,0,0,false,1+.028*Math.Sin(24*t)*(.5+.5*Math.Abs(Math.Cos(1.8*t))));
                    return t<2.5;
                case Scene.Kiss:
                    Hero(Cel.Kiss,0,0,Side<0,spring*breath+.05*Arc((t-.95)/.4));
                    return t<2.0;
                case Scene.Sulk:
                    Hero(Cel.Sulk,0,0,false,spring*breath);
                    return t<2.5;
                case Scene.Shy:
                    Hero(Cel.Blush,0,0,false,(1-.04*Ease(t/.35))*(1+.012*Math.Sin(6*t)));
                    return t<2.35;
                case Scene.Okay:
                    Hero(Cel.Cheer,0,0,false,spring*breath+.05*Arc((t-1)/.35));
                    return t<1.9;
                default:
                    Hero(Cel.Wave);
                    return t<2.2;
            }
        }

        bool Chase(double t)
        {
            double s=Side;
            // Let the dragon enter from the roomy side. If the near edge is close,
            // the pair turn around after the scare and race across the long side.
            bool turn=NearEdge<2.5;
            double bias=turn ? Math.Max(0,1.21-NearEdge) : 0;
            double direction=turn ? s : -s;
            double edge=(direction<0 ? Left : Right)+1.4;
            double end=2.1+Math.Max(1.15,(edge-.6)/5.4);
            if(t<2.1)
            {
                // The dragon runs under the jump, then turns and crouches in the same moment.
                double pass=turn ? Ease((t-1.1)/.62) : 0;
                bool turned=turn && t>=1.72;
                double start=Rest==Cel.Stand ? Mix(2,1.03,Ease(t)) : 1.03;
                int pose=t<.9 ? 1 : t<1.1 ? 2 : turn ? (turned ? 3 : 4+(int)(t*10)%4) : t<1.64 ? 2 : 3;
                Guest(At(Cel.Drake,pose),s*Mix(start,-.72+bias,pass),0,.8*(Rest==Cel.Stand ? Enter(t) : 1),(s<0)!=turned);
                Hero(t<.85 ? Cel.Think : t<1.16 ? Cel.Startle : turn && t<1.96 ? Cel.Jump : Cel.Crouch,
                    (.31+bias)*s*pass,turn ? 1.02*Arc((t-1.16)/.8) : .2*Arc((t-.85)/.45),t<1.16 ? s<0 : direction<0);
            }
            else if(t<end+.55)
            {
                double x=Mix(turn ? .31+bias : 0,edge,(t-2.1)/(end-2.1));
                if(t<end) Hero(Run(t),direction*x,.095*Math.Abs(Math.Sin(14*t)),direction>0);
                Guest(At(Cel.Drake,4+(int)((t-2.1)*11)%4),direction*Mix(turn ? -.72+bias : -1.03,edge,
                    (t-2.34)/(end-1.79)),.075*Math.Abs(Math.Sin(12*t)),.8,direction>0);
            }
            else
            {
                double back=t-end-.55;
                double entry=(direction<0 ? Right : Left)+.1;
                double duration=Math.Max(1.7,entry/2.7);
                if(back<0) return true;
                // Walk the whole way and catch a breath only after stopping.
                // Each tired step lifts, moves and plants, so the boots never glide.
                double steps=Math.Max(4,Math.Round(duration*2.4)),stride=back/duration*steps,part=(stride-Math.Floor(stride))/.68;
                if(back<duration) Hero(Cel.Walk,-direction*Mix(entry,0,(Math.Floor(stride)+Ease(part))/steps),
                    .085*Arc(part),direction>0);
                else { Hero(Cel.Pant,0,.027*Math.Abs(Math.Sin(4*back)),direction>0); return back<duration+1.15; }
            }
            return true;
        }

        bool Doors(double t)
        {
            const double NominalFront=.86, NominalSpan=.92, DoorHalf=.48, MinScale=.55;
            const double NominalReach=NominalSpan+DoorHalf*NominalFront;
            // Stay centered on the HUD by shrinking toward the near edge. Drift only once the doors would get too small.
            double fit=Math.Max(.6,Left+Right)/(2*NominalReach);
            double scale=Math.Min(1,Math.Min(fit,Math.Max(MinScale,NearEdge/NominalReach)));
            double front=NominalFront*scale, span=NominalSpan*scale, reach=NominalReach*scale;
            double s=Side;
            double center=Math.Max(reach-Left,0)-Math.Max(reach-Right,0);
            int lap=(int)(t/1.45);
            double phase=t/1.45-lap;
            double prop=Math.Max(.06,Ease(t/.2)*Ease((4.35-t)/.14));
            for(int i=0;i<3 && lap<3;i++)
            {
                double size=front*(1-i*.22)*prop;
                double a=span*(1-i*.29);
                bool open=lap==i && phase>.05 && phase<.96;
                show(1+i*2,open ? Cel.Open : Cel.Shut,center-s*a,.28*scale*i,size,s<0);
                show(2+i*2,open ? Cel.Open : Cel.Shut,center+s*a,.28*scale*i,size,s>0);
            }
            if(lap<3)
            {
                double z=1-lap*.24, doorSize=front*(1-lap*.22), rowY=.28*scale*lap;
                // Open doors have the leaf on the outside and the stone jamb inside; aim at the dark aperture center.
                double rowSpan=span*(1-lap*.29)-.05*doorSize;
                double from=lap==1 ? rowSpan : -rowSpan;
                double run=(phase-.055)/.64, chase=(phase-.265-lap*.035)/(.64-lap*.035);
                if(lap==0 && run<0) Hero(ArrivalPose,0,0,false,Math.Max(.1,1-Ease(phase/.055)));
                else if(run>=0 && run<1) Hero(Run(t),center+s*Mix(from,-from,run),
                    rowY+.043*scale*z*Math.Abs(Math.Sin(t*16)),from*s<0,z*scale*.61*DoorPass(run));
                if(chase>=0 && chase<1) show(7,Cel.Ghost,center+s*Mix(from,-from,chase),
                    rowY+.2*scale*z+.05*scale*z*Math.Cos(t*12),.36*z*scale*DoorPass(chase),from*s<0);
            }
            else Hero(t<4.7 ? Cel.Startle : Cel.Pant,0,t<4.7 ? Hop(t,4.35,.35,.24) : .025*Math.Abs(Math.Sin(5*(t-4.7))),
                false,.12+.88*Ease((t-4.35)/.14));
            return t<5.55;
        }

        static double DoorPass(double u)
        {
            return .06+.94*Ease(u/.14)*Ease((1-u)/.14);
        }

        bool Mirror(double t)
        {
            const double Cycle=1.9, End=5.6;
            double s=Side;
            double prop=(.85+.15*Ease(t/.15))*(.85+.15*Ease((End-t)/.14));
            int lap=Math.Min(2,(int)(t/Cycle));
            double u=t-lap*Cycle;
            // The spin speeds up into every reveal, and each costume lands with a small hop.
            Cel cel=u<.5 ? (lap==0 ? Cel.Think : lap==1 ? Cel.Wizard : Cel.Prince) : u<.65 ? Cel.Turn : u<.78 ? Cel.Magic :
                u<.89 ? Cel.Turn : u<.98 ? Cel.Magic : u<1.05 ? Cel.Turn : lap==0 ? Cel.Wizard : lap==1 ? Cel.Prince : Cel.Cheer;
            double lift=u<1.05 ? Hop(u,.5,.55,.2) : Hop(u,1.12,.26,.07);
            Guest(Cel.Mirror,1.06*s,0,1.18*prop);
            if(t>=End-.2) { Settle();show(2,Cel.Sit,s*1.06,.41*prop,.35*prop,Look(Cel.Sit,s>0));return t<End; }
            Hero(cel,0,lift,s<0);
            Cel reflected=cel==Cel.Turn ? Cel.Stand : cel;
            double scale=reflected==Cel.Wizard || reflected==Cel.Magic || reflected==Cel.Prince ? .31 :
                reflected==Cel.Think ? .35 : .39;
            show(2,reflected,s*1.06,(.41+.22*lift)*prop,scale*prop,Look(reflected,s>0));
            return true;
        }

        bool Kitten(double t)
        {
            double s=Side;
            bool walkIn=Rest==Cel.Stand && t<.85, leaving=t>4.3;
            double u=(t-4.3)/.85;
            double room=Backstep(.25);
            double x=(Rest==Cel.Stand ? Mix(1.85,.95,Ease(t/.88)) : .95)-.19*Ease((t-1)/.45)+1.7*Dash(u);
            // The jolt backwards is a hop. The way back happens inside the laugh, before sitting down.
            double retreat=room*Ease((t-1.73)/.32)*(1-Ease((t-3.7)/.32));
            int pose=walkIn || leaving ? (Beat(t,9) ? 2 : 3) : t<.52 ? 0 : t<1 ? 1 : t<1.39 ? 2 : t<1.65 ? 3 :
                t<1.82 ? 4 : t<2.08 ? 5 : t<2.3 ? 6 : 7;
            if(u<1) Guest(At(Cel.Kit,pose),s*x,.69*Arc((t-1.65)/.58)+(leaving ? .04*Math.Abs(Math.Sin(14*t)) : 0),
                .49*(Rest==Cel.Stand ? Enter(t) : 1)*Leave(u),(s<0)!=leaving);
            if(t>=5.2) { Settle();return t<5.4; }
            Hero(t<1.73 ? Cel.Crouch : t<2.42 ? Cel.Startle : t<4.05 ? Cel.Laugh : Cel.Wave,-s*retreat,
                t<2.42 ? .2*Arc((t-1.73)/.32) : t<4.05 ? .17*Arc((t-3.7)/.32)+.03*Math.Abs(Math.Sin(16*t)) : 0,s<0);
            return true;
        }

        bool Ball(double t)
        {
            const double Lap=1.12;
            double s=Side,k=t-.22,away=(k-3*Lap)/.75;
            if(k<0) { Guest(Cel.Ball,.36*s,.1,.33*Enter(t));Hero(Cel.Crouch,0,0,s<0);return true; }
            if(away<0)
            {
                int lap=(int)(k/Lap);
                double u=k/Lap-lap;
                Guest(Cel.Ball,s*(.36+.2*Math.Sin(Math.PI*u)),.1+(.95-.08*lap)*Arc(u),.33*Enter(t));
                Hero(u<.12 || u>.94 ? Cel.Kick : u<.83 ? Cel.Stand : Cel.Crouch,0,0,s<0);
                return true;
            }
            // The last kick sends it bouncing off instead of leaving it in the air.
            if(away<1) Guest(Cel.Ball,s*(.36+1.7*away),away<.6 ? .1*(1-away/.6)+.55*Arc(away/.6) : .2*Arc((away-.6)/.4),.33*Leave(away));
            if(away>1.75) { Settle();return away<2; }
            Hero(away<.2 ? Cel.Kick : Cel.Cheer,0,away<.2 ? 0 : Hop(away,.3,.4,.14)+Hop(away,.85,.35,.09),s<0);
            return true;
        }

        bool Spar(double t)
        {
            const double Beats=.62;
            double s=Side,u=(t-4.45)/.7;
            int phase=(int)(t/Beats);
            double p=t/Beats-phase,f=Arc(p);
            bool attack=phase==2 || phase==4, counter=phase==3 || phase==5;
            // Pointy Fencer drives the clash; raised Lunge frames the wind-up and flourish.
            bool clash=attack ? p>=.24 && p<=.80 : counter && p<=.78;
            Cel guest=phase==0 || u>0 || clash ? Cel.Fencer : Cel.Lunge;
            // Close enough for the blades to meet while keeping centers >= .95 apart.
            double x=(phase==0 ? Mix(2.3,1.34,Ease(t/.5)) : 1.34)-(attack ? .43*f : counter ? -.1*f : 0)+1.4*Dash(u);
            if(u<1) Guest(guest,s*x,phase==0 || u>0 ? .018*Math.Abs(Math.Sin(14*t)) : 0,1.26*Enter(t)*Leave(u),(s<0)!=(u>0));
            if(t>=5.2) { Settle();return t<5.4; }
            Cel hero=phase==0 ? Cel.Startle : phase>=6 ? Cel.Win :
                attack && p>=.24 && p<=.82 ? Cel.Block : counter && p>=.16 && p<=.84 ? Cel.Strike : Cel.Guard;
            Hero(hero,s*(counter ? .36*f : attack ? -.05*f : 0),Hop(t,.05,.32,.1)+Hop(t,3.74,.38,.15)+Hop(t,4.3,.34,.1),s<0);
            return true;
        }

        bool Visit(double t)
        {
            double s=Side,u=(t-3.85)/.8;
            bool leaving=u>0,walk=leaving || Rest==Cel.Stand && t<.62;
            // The flower comes out first. The gasp, the blush and the kiss answer it.
            if(u<1) Guest(t<.7 || leaving ? Cel.Courier : Cel.Flower,s*((Rest==Cel.Stand ? Mix(2.3,.92,Ease(t/.62)) : .92)+1.6*Dash(u)),
                (walk ? .05 : .012)*Math.Abs(Math.Sin((walk ? 13 : 5)*t)),(Rest==Cel.Stand ? Enter(t) : 1)*Leave(u),(s<0)!=leaving);
            if(t>=4.7) { Settle();return t<4.9; }
            Hero(t<.82 ? Cel.Wave : t<1.4 ? Cel.Startle : t<2.7 ? Cel.Blush : t<3.75 ? Cel.Kiss : Cel.Wave,0,
                Hop(t,.82,.36,.12)+Hop(t,2.7,.3,.08),s<0,t>=1.4 && t<3.75 ? 1+.012*Math.Sin(5*t) : 1);
            return true;
        }

        bool Crash(double t)
        {
            if(Current==Scene.Arcade)
            {
                double u=(t-3.3)/.55;
                if(u<1) Guest(Cel.Ghost,Side*(.72+.28*Math.Sin(t*4)+1.5*Dash(u)),.58+.26*Math.Sin(t*6),
                    .46*(Rest==Cel.Stand ? Enter(t) : 1)*Leave(u),(Side<0)!=(u>0));
                if(t>=4) { Settle();return t<4.2; }
                bool shaking=t>=.65 && t<1.4 || t>=2.85 && t<3.5;
                // Pixel hops move in steps, like the picture.
                double jump=Hop(t,1.7,.4,.24)+Hop(t,2.3,.4,.24);
                Hero(t<.65 ? Cel.Startle : t<1.4 ? Cel.Glitch : t<2.85 ? Cel.Pixel : t<3.5 ? Cel.Red : Cel.Blink,
                    shaking ? .035*Math.Sin(36*t) : 0,t<.65 ? Hop(t,0,.3,.1) : Math.Round(jump*16)/16,Side<0);
                return true;
            }
            Hero(t<.45 ? Cel.Think : t<1.45 ? (Beat(t,6) ? Cel.Glitch : Cel.Pixel) : t<2.4 ? Cel.Red : Cel.Blink,
                t>.45 && t<2.4 ? .04*Math.Sin(36*t) : 0);
            return t<2.76;
        }
    }
}
