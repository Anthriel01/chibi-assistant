using System;

namespace Chibi
{
    internal sealed partial class Scenes
    {
        const double RollRadius=.235;
        static double RollDistance(double t)
        {
            // First coast away, then roll back under the same acceleration.
            return 1.48*Arc((t-2.44)/2.28);
        }

        internal static double Spin(Cel cel,double t)
        {
            if(cel==Cel.Ball) return t*330;
            if(cel==Cel.Mango+4 || cel==Cel.Mango+5)
                return RollDistance(t)/RollRadius*180/Math.PI;
            return 0;
        }

        bool Roll(double t)
        {
            double s=Side,away=(t-6.38)/.95;
            bool walking=t<1.1 || away>0;
            int pose=walking ? (Beat(t,8) ? 0 : 1) : t<1.79 ? 2 : t<2.16 ? 3 :
                t<2.44 ? 4 : t<4.72 ? 5 : t<5.39 ? 6 : 7;
            double width=pose==0 ? .64 : pose==1 ? .76 : pose==2 ? .55 :
                pose==3 ? .49 : pose==6 ? .59 : pose==7 ? .55 : 2*RollRadius;
            double x=Mix(2.65,.84,Ease(t/1.1))-.25*Ease((t-1.79)/.37)+RollDistance(t)
                +.2*Ease((t-4.72)/.45)+1.92*Dash(away);
            double up=walking ? .03*Math.Abs(Math.Sin(16*t)) :
                Hop(t,1.1,.29,.08)+Hop(t,4.72,.4,.2)+Hop(t,5.39,.28,.08);
            if(away<1) Guest(At(Cel.Mango,pose),s*x,up,width*Enter(t)*Leave(away),(s<0)!=(away>0));
            if(away>=1) { Settle(); return away<1.22; }
            Hero(t<1.1 ? Waking(t,1.1) : t<1.9 ? Cel.Wave : t<2.4 ? Cel.Crouch :
                t<2.74 ? Cel.Kick : t<4.3 ? Cel.Stand : t<5.1 ? Cel.Startle : t<6.38 ? Cel.Laugh : Cel.Wave,
                0,Hop(t,4.57,.41,.19),s<0);
            return true;
        }
    }
}
