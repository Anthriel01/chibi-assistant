using System;

namespace Chibi
{
    internal sealed partial class Scenes
    {
        static Cel At(Cel sheet,int pose) { return (Cel)((int)sheet+pose); }
        internal static readonly string[] DuelStyles={"Oyun","Piksel","Anime","Chibi","Çizgi roman"};

        // One row per duel sheet. Poses share one drawing scale inside a sheet, but every packed frame is stretched
        // to the same longest edge, so Sizes restores the drawn proportions. Feet is the distance from the frame
        // center to the boots in 192 px frames, which keeps the boots planted when the pose changes.
        static readonly double[][] DuelSizes={
            new[]{1,1.01,1.207,1.01}, new[]{1,1.023,1.378,1.008}, new[]{1,1.02,1.32,1}, new[]{1,1.015,1.42,1.01},
            new[]{1,.983,1.291,.987,.948,.952,.887,.978}
        };
        static readonly double[][] DuelFeet={
            new double[]{-20,0,0,-19}, new double[]{-22,0,0,-22}, new double[]{-26,-2,0,-21}, new double[]{-18,2,0,-14},
            new double[]{-16,3,0,-18,-16,-17,-2,-15}
        };
        // Standing size, step from the guard to a lunge with the rear boot planted, height of the lunging blade
        // and distance from the hero to the point where its tip meets the raised wooden sword.
        static readonly double[] DuelScale={1.24,1.17,1.17,1.17,1.17};
        static readonly double[] DuelStep={.287,.302,.272,.303,.265};
        static readonly double[] DuelBlade={.78,.76,.756,.675,.668};
        static readonly double[] DuelParry={.255,.24,.23,.255,.255};
        static readonly double[] DuelReach={.218,.22,.216,.242,.246};
        static readonly double[] PizzaSizes={1,1,1.004,1,1.008,1.008,1.016,1.008};
        static readonly double[] PizzaFeet={-18,-18,2,0,10,-13,-3,-13};

        // x is where the boots stand. Both Dante sheets are drawn facing left.
        void Dante(Cel cel,double x,double y,double size,double feet,bool flip)
        { Guest(cel,x+(flip ? feet : -feet)*size/192,y,size,flip); }

        // Every exchange ends with the blades touching. The last attack passes under the jump.
        bool Duel(double t)
        {
            const double Slide=.12, Give=.305, Plant=.135, Out=7.58, Gone=8.5;
            double s=Side,away=(t-Out)/(Gone-Out);
            double beat=(t-1.45)/1.02;
            int round=(int)Math.Floor(beat);
            double u=beat-round;
            bool trading=round>=0 && round<5;
            bool attack=trading && round%2==0;
            bool counter=trading && !attack;
            bool leaving=away>0, illustrated=Style==4, lunging=trading && u>(round==4 ? .34 : .28) && u<(round==4 ? .64 : .75);
            double thrust=Ease((u-.26)/.26)*(1-Ease((u-.54)/.42));

            // The original guard looks over one shoulder, winding up with the blade behind him.
            int pose=t<1 || leaving ? 0 : t>=6.55 ? 3 : lunging ? 2 : 1;
            if(illustrated)
            {
                if(t<.88 || leaving) pose=Beat(t,7) ? 4 : 5;
                else if(t>=7.04) pose=7;
                else if(counter && u>=.02 && u<=.28) pose=6;
            }
            double scale=DuelScale[Style]*DuelSizes[Style][pose];
            double contact=.5*DuelScale[Style]*DuelSizes[Style][2]+(counter ? DuelParry[Style] : DuelReach[Style]);
            double guard=contact+DuelStep[Style]+Slide;
            double x=Mix(guard+1.05,guard,Ease(t/.87))+1.6*Dash(away);
            // The last lunge stops short, and is over sooner, so it passes under the jump.
            if(attack) x-=(round==4 ? .4 : 1)*Slide*thrust;
            // He gives ground before the counter arrives, then parries it with the outstretched blade.
            if(counter) x+=Give*Ease((u-.1)/.3)*(1-Ease((u-.62)/.38));
            if(pose==2) x-=DuelStep[Style];

            if(away<1)
            {
                // The guard in each row of the original atlas looks right. The other poses look left.
                bool reversed=!illustrated && pose==1;
                bool flip=(s<0)^leaving^reversed;
                Dante(illustrated ? At(Cel.FencerHD,pose) : At(Cel.Rival,4*Style+pose),s*x,
                    t<.87 || leaving ? .014*Math.Abs(Math.Sin(11*t)) : 0,scale*Enter(t)*Leave(away),DuelFeet[Style][pose],flip);
            }
            if(t>=Gone) { Settle();return t<Gone+.2; }

            double dodge=round==4 ? Arc((u-.12)/.75) : 0;
            bool striking=counter && u>.25 && u<.86;
            Cel hero=t<.67 ? Waking(t,.67) : t<1.1 ? Cel.Startle : t>=7.55 ? Cel.Wave :
                t>=6.55 ? Cel.Win : dodge>.05 ? Cel.Jump : attack && round<4 && u>.30 && u<.77 ? Cel.Block :
                striking ? Cel.Strike : counter && u>.06 && u<.96 ? Cel.Crouch : Cel.Guard;
            // The parry holds until the hit lands and only then gives way.
            double step=striking ? Plant+(Give-Plant)*thrust : attack && round<4 ? -.07*Arc((u-.52)/.36) : 0;
            Hero(hero,s*step,.84*dodge+(striking ? (DuelBlade[Style]-.48)*Arc((u-.25)/.61) : 0),s<0);
            return true;
        }

        bool Pizza(double t)
        {
            const double Out=6.42, Gone=7.42;
            double s=Side,away=(t-Out)/(Gone-Out);
            bool leaving=away>0,walk=t<1.2 || leaving;
            double offer=Ease((t-2.42)/.4)*(1-Ease((t-3.75)/.36));
            int pose=walk ? (Beat(t,6) ? 0 : 1) : t<1.84 ? 2 : t<2.62 ? 3 : t<3.95 ? 4 :
                t<4.82 ? 5 : t<5.72 ? 6 : 7;
            // The slice stops at the hero's hand instead of covering the face.
            if(away<1) Dante(At(Cel.Pizza,pose),s*(Mix(2.47,1.12,Ease(t/1.2))-.09*offer+1.6*Dash(away)),
                walk ? Math.Abs(Math.Sin(18*t))*.015 : pose==6 ? .045*Math.Abs(Math.Sin(11*t)) : 0,
                1.16*PizzaSizes[pose]*Enter(t)*Leave(away),PizzaFeet[pose],(s<0)!=leaving);
            if(t>=Gone) { Settle();return t<Gone+.2; }
            Hero(t<1.25 ? Waking(t,1.25) : t<1.95 ? Cel.Think : t<2.72 ? Cel.Startle : t<3.95 ? Cel.Kiss :
                t<4.84 ? Cel.Cheer : t<5.87 ? Cel.Laugh : Cel.Wave,.13*s*offer,
                Hop(t,1.9,.48,.12)+Hop(t,2.72,.32,.06)+Hop(t,3.95,.36,.09)+(t>=4.84 && t<5.87 ? .03*Math.Abs(Math.Sin(14*t)) : 0),s<0);
            return true;
        }

        bool RabbitLesson(double t)
        {
            double s=Side,p=(t-1.73)/.65,u=(t-4.85)/.94;
            bool leaving=u>0;
            double hop=3*u-Math.Floor(3*u);
            int pose=leaving ? (hop<.25 ? 4 : hop<.75 ? 5 : 6) : t<.48 ? 0 : t<.88 ? 1 : t<1.39 ? 2 : p<0 ? 3 :
                p<.31 ? 4 : p<.81 ? 5 : p<1 ? 6 : p<1.18 ? 3 : 7;
            if(u<1) Guest(At(Cel.Hare,pose),s*(Mix(.93,.73,Ease(p))+1.6*Unit(u)),leaving ? .2*Arc(hop)*Leave(u) : .58*Arc(p),
                .56*(Rest==Cel.Stand ? Enter(t) : 1)*Leave(u),(s<0)!=leaving);
            if(t>=5.85) { Settle();return t<6.05; }
            double copy=(t-3.13)/.7;
            Hero(t<.9 ? Cel.Think : t<1.8 ? Cel.Wave : t<2.75 ? Cel.Startle :
                copy<0 ? Cel.Crouch : copy<1 ? Cel.Jump : t<4.05 ? Cel.Crouch : t<4.9 ? Cel.Laugh : Cel.Wave,
                -s*Backstep(.12)*Ease((t-1.8)/.28)*(1-Ease(copy)),
                .72*Arc(copy)+.14*Arc((t-1.8)/.28)+(t>=4.05 && t<4.9 ? .04*Math.Abs(Math.Sin(16*t)) : 0),s<0);
            return true;
        }

        bool ClockBird(double t)
        {
            double s=Side,u=Unit((t-1.64)/3.16),away=(t-5.5)/.95;
            bool leaving=away>0;
            double rise=Ease(u*4)*(1-Ease((u-.75)*4));
            int pose=leaving ? (away<.14 ? 2 : 4+(int)(t*10)%3) : t<.47 ? 0 : t<1.25 ? 1 : t<1.64 ? 2 : t<1.94 ? 3 :
                u<.94 ? 4+(int)(t*10)%3 : t<4.96 ? 7 : 0;
            if(away<1) Guest(At(Cel.Raven,pose),s*(.93-.96*Math.Sin(Math.PI*u)+1.6*Dash(away)),
                rise*(1.28+.1*Math.Sin(5*t))+1.1*Ease(away),.59*(Rest==Cel.Stand ? Enter(t) : 1)*Leave(away),
                (s<0)!=(leaving || u>.5 && t<4.96));
            if(t>=6.5) { Settle();return t<6.7; }
            Hero(t<.85 ? Cel.Think : t<1.95 ? Cel.Wave : u<.76 ? Cel.Crouch : t<4.82 ? Cel.Startle :
                t<5.55 ? Cel.Cheer : Cel.Wave,0,0,s<0);
            return true;
        }

        bool Mail(double t)
        {
            double s=Side,u=(t-5.85)/.85;
            bool leaving=u>0;
            int pose=leaving || t<1.28 ? (Beat(t,10) ? 0 : 1) : t<1.73 ? 2 : t<2.31 ? 3 :
                t<3 ? 4 : t<4.39 ? 5 : t<5.14 ? 6 : 7;
            double stop=Ease(t/1.54);
            if(u<1) Guest(At(Cel.Fox,pose),s*(Mix(2.65,.95,stop)-.13*Arc((t-1.24)/.51)+1.8*Dash(u)),
                leaving || t<1.28 ? .078*Math.Abs(Math.Sin(15.7*t)) : 0,.85*Enter(t)*Leave(u),(s<0)!=leaving);
            if(t>=6.75) { Settle();return t<6.95; }
            // Stay on both feet between the surprise and the letter instead of sitting down again.
            Hero(t<1.27 ? Waking(t,1.27) : t<1.86 ? Cel.Startle : t<3.18 ? Cel.Stand :
                t<4.43 ? Cel.Blush : t<5.13 ? Cel.Kiss : Cel.Wave,0,Hop(t,3.18,.3,.07),s<0);
            return true;
        }
    }
}
