using System;

namespace Chibi
{
    internal sealed partial class Scenes
    {
        // Longest edge of every packed frame in standing hero heights. Sheets are drawn with the guest entering
        // from the right, so everything is mirrored when the roomy side is on the left.
        static readonly double[] NelSizes={1.05,1.05,1.12,1.12,2.36,1.42,.86,1.05};
        static readonly double[] LittleSizes={.56,.56,.56,.56,1,1,.58,1.08};
        internal const int CloudActor=2, HeadActor=3;
        // Where the child sits when the hero and the child are separate drawings.
        internal const double HeadUp=.72;

        internal static Cel PerchCel { get { return At(Cel.LittleNel,7); } }
        internal int PerchMask { get { return Mavi ? 1 : 1|1<<HeadActor; } }

        // The last picture of the hideaway doubles as the resting pose, so nothing moves when the scene ends.
        internal void Perch()
        {
            if(Mavi) { show(0,PerchCel,0,0,LittleSizes[7],false);return; }
            // Thinking is the seated pose that looks up in every pack.
            show(0,Cel.Think,0,0,.88,RestFlip(Cel.Think));
            show(HeadActor,At(Cel.LittleNel,6),0,HeadUp,LittleSizes[6],false);
        }

        // Decides who is drawn on top when a window appears: 1 raises the new actor, -1 raises the hero.
        internal static int Layer(Scene scene,int actor)
        {
            if(scene==Scene.Reunion) return actor==CloudActor ? 1 : 0;
            if(scene==Scene.Hideaway) return actor==HeadActor ? 1 : -1;
            return scene==Scene.Doors ? -1 : 0;
        }

        void Nel(int pose,double x,double y,double grow,bool flip)
        { show(1,At(Cel.Nel,pose),x,y,NelSizes[pose]*grow,flip); }

        void Little(int actor,int pose,double x,double y,double grow,bool flip)
        { show(actor,At(Cel.LittleNel,pose),x,y,LittleSizes[pose]*grow,flip); }

        bool Reunion(double t)
        {
            const double Notice=.75, Charge=1.3, Off=2, Hit=2.42, Swap=2.62, Clear=2.95, Up=4.8, Bye=5.85, Out=7, Gone=7.9;
            double s=Side,away=(t-Out)/(Gone-Out);
            bool left=s<0,hugging=t>=Swap && t<Up;
            // The pair is wider than one hero. Near an edge it lies a little further in.
            double shift=s*Math.Max(0,.74-NearEdge);

            if(t<Notice) Nel(Beat(t,6) ? 1 : 2,s*Mix(2.7,1.95,t/Notice),.03*Math.Abs(Math.Sin(11*t)),Enter(t),left);
            else if(t<Charge) Nel(0,s*1.95,Hop(t,Notice+.08,.34,.16),1,left);
            else if(t<Off) Nel(Beat(t,10) ? 1 : 2,s*Mix(1.95,.98,(t-Charge)/(Off-Charge)),.06*Math.Abs(Math.Sin(15*t)),1,left);
            else if(t<Swap) Nel(3,s*Mix(.98,.14,(t-Off)/(Hit-Off)),.08*Unit((t-Off)/(Hit-Off))+.42*Arc((t-Off)/(Hit-Off)),1,left);
            else if(hugging)
            {
                if(!Mavi) Nel(6,s*.4,.02*Math.Abs(Math.Sin(6*t)),1,left);
            }
            else if(t<Bye) Nel(6,s*Mix(Mavi ? Math.Max(0,.74-NearEdge)+.46 : .4,.86,Ease((t-Up)/.34)),
                Hop(t,Up,.34,.12)+.025*Math.Abs(Math.Sin(13*t)),1,left);
            else if(t<Out) Nel(7,s*Mix(.86,.96,Ease((t-Bye)/.3)),Hop(t,Bye,.3,.08),1,left);
            else if(away<1) Nel(Beat(t,9) ? 1 : 2,s*(.96+1.8*Dash(away)),.05*Math.Abs(Math.Sin(14*t)),Leave(away),!left);

            // The cloud expands from chest height on impact and covers both bodies across the pose swap.
            if(t>=Hit-.04 && t<Clear+.36)
            {
                double puff=Ease((t-Hit+.04)/.18)*(1-Ease((t-Clear)/.36));
                double cloudX=Mix(s*.08,Mavi ? shift : s*.18,Ease((t-Hit+.04)/(Swap-Hit+.04)));
                show(CloudActor,At(Cel.Nel,4),cloudX,Mix(.46,-.15,puff),
                    NelSizes[4]*Math.Max(.06,puff)*(1+.02*Math.Sin(30*t)),left);
            }

            if(t>=Gone) { Settle();return t<Gone+.2; }
            if(hugging && Mavi) { show(0,At(Cel.Nel,5),shift,0,NelSizes[5]*(1+.012*Math.Sin(6*t)),left);return true; }
            double riseX=t>=Up && Mavi ? (shift-s*Math.Min(.22,Math.Max(0,NearEdge-.45)))*(1-Ease((t-Up)/.34)) : 0;
            Hero(t<Charge ? Waking(t,Charge) : t<Swap ? Cel.Startle : hugging ? Cel.Sit : t<Bye ? Cel.Laugh : Cel.Wave,
                riseX,Hop(t,Charge,.3,.1)+Hop(t,Up,.34,.1),left);
            return true;
        }

        bool Hideaway(double t)
        {
            const double Stop=1.45, Threat=2.75, Flee=3.35, Hide=3.95, Shoo=5.35, Safe=6.75, Climb=7.05, Land=7.6;
            double s=Side,run=(t-Shoo-.38)/.9;
            bool left=s<0;
            // Keep the child tucked right behind the hero's back so the peeking edge never floats in empty air.
            double behind=-s*Math.Min(.3,Math.Max(.12,NearEdge-.32));
            double shooX=t>=Shoo && t<Safe-.2
                ? (Mavi ? s*.08*Ease((t-Shoo)/.16)*(1-Ease((t-Safe+.5)/.3)) : s*.08*Arc((t-Shoo)/.6))
                : 0;

            if(t>=Land) { Perch();return t<Land+.35; }

            if(t<Stop)
            {
                // Small planted steps, slower toward the end.
                double steps=6*(1-Math.Pow(1-t/Stop,1.4)),part=(steps-Math.Floor(steps))/.7;
                Little(1,0,s*Mix(2.35,.84,(Math.Floor(steps)+Ease(part))/6),.05*Arc(part),Enter(t),left);
            }
            else if(t<Threat+.2) Little(1,1,s*.84,Hop(t,Stop,.28,.05),1,left);
            else if(t<Flee) Little(1,2,s*(.84+.012*Math.Sin(42*t)),Hop(t,Threat+.2,.26,.12),1,left);
            else if(t<Hide) Little(1,0,Mix(s*.84,behind,(t-Flee)/(Hide-Flee)),.07*Math.Abs(Math.Sin(16*t)),1,left);
            else if(t<Climb)
            {
                if(!Mavi || t>=Shoo) Little(1,3,shooX+behind,Hop(t,Safe,.26,.06),1,left);
            }
            else
            {
                double u=(t-Climb)/(Land-Climb);
                Little(HeadActor,6,behind*(1-Ease(u)),HeadUp*Unit(u)+.42*Arc(u),1,false);
            }

            if(t>=Threat && run<1)
            {
                double creep=.16*Ease((t-Hide)/1.1);
                bool flees=run>0,gallop=flees || t<Hide-.2;
                int pose=gallop ? 4+(int)(t*10)%4 : t<Shoo+.08 ? (t<Hide+.55 ? 1 : 3) : 2;
                Cel cel=At(Cel.Drake,pose);
                show(2,cel,s*(Mix(2.9,1.5,Ease((t-Threat)/(Hide-.2-Threat)))-creep+1.9*Dash(run)),
                    gallop ? .05*Math.Abs(Math.Sin(12*t)) : Hop(t,Shoo+.08,.3,.14),
                    .8*Scale(cel)*Enter(t-Threat)*Leave(run),left!=flees);
            }

            if(Mavi && t>=Hide && t<Shoo)
                show(0,At(Cel.LittleNel,4),-s*Math.Min(.1,Math.Max(0,NearEdge-.5)),0,LittleSizes[4],left);
            else if(Mavi && t>=Shoo && t<Safe-.2)
                show(0,At(Cel.LittleNel,5),shooX,Hop(t,Shoo,.26,.08),LittleSizes[5],left);
            else
            {
                // Alternate packs settle into their resting Think orientation before landing so Perch never snaps.
                if(!Mavi && t>=Climb-.12) still=true;
                Hero(t<Stop ? Waking(t,Stop) : t<Threat+.2 ? Cel.Wave : t<Hide ? Cel.Startle : t<Shoo ? Cel.Guard :
                    t<Safe-.2 ? Cel.Strike : t<Climb-.12 ? Cel.Laugh : Cel.Think,
                    shooX,Hop(t,Threat+.2,.28,.08)+Hop(t,Shoo,.3,.1),left);
            }
            return true;
        }
    }
}
