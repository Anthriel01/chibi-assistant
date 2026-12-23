using System;

namespace Chibi
{
    internal sealed partial class Scenes
    {
        static Cel At(Cel sheet,int pose) { return (Cel)((int)sheet+pose); }

        // Keep the sword hands facing one another. Body centers stay a full height apart.
        bool Duel(double t)
        {
            double s=Side;
            double beat=(t-1.45)/1.02;
            int round=(int)Math.Floor(beat);
            double u=beat-round;
            bool trading=round>=0 && round<5;
            bool attack=trading && round%2==0;
            bool counter=trading && !attack;
            double thrust=Ease((u-.18)/.32)*(1-Ease((u-.54)/.42));
            double approach=Ease(t/.87)*(1-Ease((t-7.58)/1.08));
            int pose=t<1 || t>7.58 ? 0 : t>=6.55 ? 3 : attack && u>.22 && u<.83 ? 2 : 1;
            double distance=Mix(2.46,1.51,approach)-(attack ? .4*thrust : 0);
            double dodge=round==4 ? Arc((u-.12)/.75) : 0;
            double lunge=counter ? .44*thrust : attack ? -.08*thrust : 0;
            Cel hero=t<.67 ? Waking(t,.67) : t<1.1 ? Cel.Startle : t>=7.55 ? Cel.Wave :
                t>=6.55 ? Cel.Win : dodge>.05 ? Cel.Jump : attack && u>.2 && u<.82 ? Cel.Block :
                counter && u>.19 && u<.87 ? Cel.Strike : Cel.Guard;
            Guest(At(Cel.Rival,4*Style+pose),s*distance,
                counter ? .09*thrust : .035*Math.Abs(Math.Sin(10*t))*(1-approach),pose==2 ? 1.53 : 1.17,(s<0)!=(t>7.58));
            Hero(hero,s*lunge,.77*dodge+(round==3 ? .24*thrust : 0),s<0);
            return t<8.68;
        }

        bool Pizza(double t)
        {
            double s=Side;
            bool leaving=t>6.42,walk=t<1.2 || leaving;
            double approach=Ease(t/1.2)*(1-Ease((t-6.42)/1.2));
            double offer=Ease((t-2.38)/.42)*(1-Ease((t-3.82)/.41));
            int pose=walk ? (Beat(t,6) ? 0 : 1) : t<1.84 ? 2 : t<2.62 ? 3 : t<4 ? 4 :
                t<4.82 ? 5 : t<5.72 ? 6 : 7;
            Guest(At(Cel.Pizza,pose),s*(Mix(2.47,1.12,approach)-.21*offer),
                walk ? Math.Abs(Math.Sin(18*t))*.055 : pose==6 ? .045*Math.Abs(Math.Sin(11*t)) : 0,1.16,(s<0)!=leaving);
            Hero(t<1.25 ? Waking(t,1.25) : t<1.95 ? Cel.Think : t<2.72 ? Cel.Startle : t<3.9 ? Cel.Kiss :
                t<4.84 ? Cel.Cheer : t<5.87 ? Cel.Laugh : Cel.Wave,.13*s*offer,.12*Arc((t-1.9)/.48),s<0);
            return t<7.62;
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
                rise*(1.15+.1*Math.Sin(5*t))+1.1*Ease(away),.59*(Rest==Cel.Stand ? Enter(t) : 1)*Leave(away),
                (s<0)!=(leaving || u>.5 && u<.92));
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
