using System;

namespace Chibi
{
    internal enum Scene
    {
        Wave, Giggle, Bounce, Tickle, Kiss, Sulk, Shy, Okay, Ball, Kitten, Error,
        Dragon, Doors, Wardrobe, Courier, Duel, Arcade, Clockwork, Aard, Igni, Quen, Yrden, Axii,
        Pizza, Rabbit, Raven, Mail
    }

    internal delegate void Draw(int actor, Cel cel, double x, double up, double size, bool flip);

    // Positions and sizes are measured in standing character heights, relative to the feet.
    internal sealed partial class Scenes
    {
        public static readonly string[] Names = { "Selam", "Kahkaha", "Zıpla", "Gıdıkla", "Öpücük",
            "Küs", "Utan", "Tamam!", "Top sektir", "Kedi misafiri", "Sistem hatası", "Ejderha nöbeti", "Kapı labirenti",
            "Sihirli gardırop", "Neon çiçek", "Dante ile düello", "Piksel kaçağı", "Saatçi ile düello",
            "Aard · Rüzgâr", "Igni · Şeker molası", "Quen · Savunma", "Yrden · Tuzak", "Axii · Uyku",
            "Dante ile pizza molası", "Tarçın · Zıplama dersi", "Çark · Kurmalı kuzgun", "Kum tilkisi · Mektup" };
        readonly Draw show;
        public double Left, Right;
        public int Style;
        public Cel Rest;
        public Cel ArrivalPose=Cel.Sit;
        public double FrameTime { get; private set; }
        // Set for the pack whose relaxed poses are drawn looking left. Sword and spell poses look right in every pack.
        public bool FacesLeft;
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
            show(0,cel,x,y,size*factor,still ? false : Look(cel,flip));
            still=false;
        }

        // Scenes ask for a direction, true meaning left. This turns it into a mirror flag for the drawn pose.
        bool Look(Cel cel,bool left)
        {
            bool company=Current>=Scene.Ball && Current!=Scene.Error && Current!=Scene.Doors;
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
        static double Enter(double t) { return .15+.85*Ease(t/.2); }
        static double Leave(double u) { return 1-.85*Ease((u-.72)/.28); }
        static double Dash(double u) { u=Unit(u); return u*u*(1.7-.7*u); }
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
                case Scene.Rabbit: return Hop(t);
                case Scene.Raven: return ClockBird(t);
                case Scene.Mail: return Mail(t);
                case Scene.Courier: return Visit(t);
                case Scene.Arcade: case Scene.Error: return Crash(t);
                default: return Current>=Scene.Aard && Current<=Scene.Axii ? Signs(t) : React(t);
            }
        }

        bool React(double t)
        {
            switch(Current)
            {
                case Scene.Bounce:
                    double p=(t-.25)/1.05;
                    Hero(t<.25 || t>1.3 ? Cel.Crouch : Cel.Jump,0,.78*Arc(p));
                    return t<1.65;
                case Scene.Giggle:
                    Hero(Cel.Laugh);
                    return t<2.1;
                case Scene.Tickle:
                    Hero(Cel.Laugh,.035*Math.Sin(20*t),0);
                    return t<2.5;
                case Scene.Kiss:
                    Hero(Cel.Kiss);
                    return t<2.0;
                case Scene.Sulk:
                    Hero(Cel.Sulk);
                    return t<2.5;
                case Scene.Shy:
                    Hero(Cel.Blush,.03*Math.Sin(4*t));
                    return t<2.35;
                case Scene.Okay:
                    Hero(Cel.Cheer);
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
                double back=t-end-.6;
                double entry=(direction<0 ? Right : Left)+.35;
                double duration=Math.Max(1.9,entry/2.5);
                if(back<0) return true;
                // Walk the whole way and catch a breath only after stopping.
                if(back<duration) Hero(Cel.Walk,-direction*Mix(entry,0,back/duration),
                    .05*Math.Abs(Math.Sin(7*back)),direction>0);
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
            for(int i=0;i<3 && lap<3;i++)
            {
                double size=front*(1-i*.22);
                double a=span*(1-i*.32);
                bool open=lap==i && phase>.1;
                show(1+i*2,open ? Cel.Open : Cel.Shut,center-s*a,.28*scale*i,size,s<0);
                show(2+i*2,open ? Cel.Open : Cel.Shut,center+s*a,.28*scale*i,size,s>0);
            }
            if(lap<3)
            {
                double z=1-lap*.23, rowSpan=span*(1-lap*.32), rowY=.28*scale*lap;
                double from=lap==1 ? rowSpan : -rowSpan;
                if(phase<.79) Hero(Run(t),center+s*Mix(from,-from,(phase-.11)/.68),
                    rowY+.055*scale*Math.Abs(Math.Sin(t*16)),from*s<0,z*scale*.68);
                if(phase>.28) show(7,Cel.Ghost,center+s*Mix(from,-from,(phase-.28)/.72),
                    rowY+.2*scale*z+.05*scale*Math.Cos(t*12),.38*z*scale,from*s<0);
            }
            else Hero(t<4.7 ? Cel.Startle : Cel.Pant,0,.28*Arc((t-4.35)/.5));
            return t<5.55;
        }

        bool Mirror(double t)
        {
            double s=Side;
            Guest(Cel.Mirror,1.06*s,0,1.18);
            double u=t%2.25;
            Cel costume=t<2.25 ? Cel.Wizard : Cel.Prince;
            Cel cel=u<.42 ? (t<2.25 ? Cel.Think : Cel.Wizard) : u<.61 ? Cel.Turn :
                u<.9 ? Cel.Magic : u<1.06 ? Cel.Turn : u<1.32 ? Cel.Magic : costume;
            if(t>=4.5) cel=t<4.98 ? Cel.Magic : Cel.Cheer;
            Hero(cel,0,.23*Arc((u-.42)/.9),s<0);
            show(2,cel,s*1.06,.24,.64,Look(cel,s>0));
            return t<5.7;
        }

        bool Kitten(double t)
        {
            double s=Side;
            bool walkIn=Rest==Cel.Stand && t<.85, leaving=t>4.3;
            double u=(t-4.3)/.85;
            double room=Backstep(.25);
            double x=(Rest==Cel.Stand ? Mix(1.85,.95,Ease(t/.88)) : .95)-.19*Ease((t-1)/.45)+1.7*Dash(u);
            // The jolt backwards is a hop. The way back happens inside the laugh, before sitting down.
            double retreat=room*Ease((t-1.73)/.32)*(1-Ease((t-3.35)/.5));
            int pose=walkIn || leaving ? (Beat(t,9) ? 2 : 3) : t<.52 ? 0 : t<1 ? 1 : t<1.39 ? 2 : t<1.65 ? 3 :
                t<1.82 ? 4 : t<2.08 ? 5 : t<2.3 ? 6 : 7;
            Guest(At(Cel.Kit,pose),s*x,.69*Arc((t-1.65)/.58)+(leaving ? .04*Math.Abs(Math.Sin(14*t)) : 0),
                .49*(Rest==Cel.Stand ? Enter(t) : 1)*Leave(u),(s<0)!=leaving);
            if(t>=5) { Settle();return t<5.2; }
            Hero(t<1.73 ? Cel.Crouch : t<2.42 ? Cel.Startle : t<4.05 ? Cel.Laugh : Cel.Wave,-s*retreat,
                t<2.42 ? .1*Arc((t-1.73)/.32) : t<4.05 ? .06*Math.Abs(Math.Sin(16*t)) : 0,s<0);
            return true;
        }

        bool Ball(double t)
        {
            double s=Side;
            double u=(t%1.32)/1.32;
            double x=.38+1.3*Math.Sin(Math.PI*u);
            Guest(Cel.Ball,x*s,.09+(.95-.1*(int)(t/1.32))*Arc(u),.33, u>.5);
            Hero(t>3.96 ? Cel.Cheer : u<.18 || u>.94 ? Cel.Kick : u<.75 ? Cel.Think : Cel.Crouch,0,0,s<0);
            return t<4.35;
        }

        bool Spar(double t)
        {
            double s=Side;
            int phase=(int)(t/.69);
            double f=Arc(t/.69-phase);
            bool attack=phase==2 || phase==4, counter=phase==3 || phase==5;
            Guest(attack ? Cel.Lunge : Cel.Fencer,s*(1.46-(attack ? .34*f : 0)),0,1,s<0);
            Hero(phase==0 ? Cel.Startle : phase>=6 ? Cel.Win : attack ? Cel.Block : counter ? Cel.Strike : Cel.Guard,
                s*(counter ? .43*f : 0),phase==5 ? .32*f : 0,s<0);
            return t<5.36;
        }

        bool Visit(double t)
        {
            double s=Side;
            Guest(t<1.6 ? Cel.Courier : Cel.Flower,s*(Rest==Cel.Stand ? Mix(2.3,.92,Ease(t/1.4)) : .92),
                .04*Math.Abs(Math.Sin(6*t)),1,s<0);
            Hero(t<1 ? Cel.Wave : t<1.7 ? Cel.Startle : t<3.55 ? Cel.Blush : Cel.Kiss,0,.12*Arc((t-1.7)/.46),s<0);
            return t<4.5;
        }

        bool Crash(double t)
        {
            if(Current==Scene.Arcade)
            {
                Guest(Cel.Ghost,Side*(.72+.28*Math.Sin(t*4)),.58+.26*Math.Sin(t*6),.46,Side<0);
                Hero(t<.65 ? Cel.Startle : t<1.45 ? Cel.Glitch : t<3.6 ? Cel.Pixel : Cel.Red,
                    .12*Math.Sin(11*t),.34*Arc((t-2)/.77),Side<0);
                return t<4.2;
            }
            Hero(t<.45 ? Cel.Think : t<1.45 ? (Beat(t,6) ? Cel.Glitch : Cel.Pixel) : t<2.4 ? Cel.Red : Cel.Blink,
                t>.45 && t<2.4 ? .04*Math.Sin(36*t) : 0);
            return t<2.76;
        }
    }
}
