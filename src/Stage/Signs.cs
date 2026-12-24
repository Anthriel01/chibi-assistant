using System;

namespace Chibi
{
    internal sealed partial class Scenes
    {
        // Each stance was trimmed separately. Keep the head at the same scale when Geralt kneels.
        static readonly double[] WitcherScale={1,1,1,.98,.97,.93,.84,1};
        static readonly int[] CastPose={4,5,3,6,7};
        static readonly double[] HoldUntil={.75,1.97,2.32,1.1,2.2};

        void SignGuest(double t,double s)
        {
            int index=Current-Scene.Aard;
            bool leaving=t>5.12;
            double walk=leaving ? (t-5.12)/.98 : t/.86;
            double phase=walk*3;
            double stride=Math.Abs(Math.Sin(phase*Math.PI));
            double p=t-1.46;
            int pose=0;
            if(walk<1)
                pose=1+((int)phase%2);
            else if(p>=-.08 && p<HoldUntil[index]) pose=CastPose[index];
            else if(p>=-.26 && p<-.08) pose=3;

            double approach=leaving ? 1-Ease(walk) : Ease(walk);
            double reach=Ease((p+.22)/.24)*(1-Ease((p-HoldUntil[index]+.2)/.2));
            double x=Mix(Math.Min(2.86,Math.Max(Left,Right)+.65),1.61,approach)-.055*reach;
            double size=1.16*WitcherScale[pose]*Enter(t)*(leaving ? Leave(walk) : 1);
            Guest(At(Cel.Witcher,pose),s*x,walk<1 ? .035*stride : 0,size,(s<0)!=leaving);
        }

        bool Signs(double t)
        {
            double s=Side;
            SignGuest(t,s);
            if(t<1.46) { Hero(t<.89 ? Waking(t,.89) : Cel.Wave,0,0,s<0);return true; }
            if(t>5.66 && Current!=Scene.Axii) { Settle();return t<6.1; }
            double p=t-1.46;
            switch(Current)
            {
                case Scene.Aard:
                    if(p<.96) show(2,Cel.Wind,s*Mix(1.15,-Backstep(.7),p/.96),.3,
                        .72*Math.Max(.06,Ease(p/.18)*(1-Ease((p-.66)/.30))),s>0);
                    double blow=Ease((p-.35)/.65)*(1-Ease((p-1.48)/1.35));
                    Hero(p<.4 ? Cel.Startle : p<1.12 ? Cel.Jump : p<1.48 ? Cel.Crouch :
                        p<2.84 ? Run(t) : Cel.Pant,-s*Backstep(.76)*blow,.52*Arc((p-.4)/.72),p>=1.48 ? s>0 : s<0);
                    break;
                case Scene.Igni:
                    Hero(p<2.76 ? Cel.Cheer : Cel.Laugh,0,0,s<0);
                    if(p<2.76)
                    {
                        // Pin the handle to the raised hand, including while the treat scales in and out.
                        double stick=(p<1.8 ? .74 : .76)*Enter(p)*Leave(p-1.76);
                        show(2,p<1.8 ? Cel.Candy : Cel.Toast,(.16+stick/2)*s,.41-.15*stick,stick,s<0);
                    }
                    if(p>.1 && p<1.95)
                    {
                        // The narrow end of the flame stays on the palm; the plume grows toward the treat.
                        double length=(.315+.016*Math.Sin(p*20))*Math.Max(.06,Ease((p-.1)/.34)*(1-Ease((p-1.73)/.22)));
                        show(3,Cel.Fire,(1.18-length/2)*s,.395-.27*length,length,s<0);
                    }
                    break;
                case Scene.Quen:
                    // A low ward deflects the ball up and over Mavi's head.
                    if(p<2.3) show(2,Cel.Shield,s*.92,0,.63*Enter(p)*Leave(p-1.3),false);
                    double rebound=(p-.68)/1.18;
                    if(rebound<1)
                    {
                        double x=rebound<0 ? Mix(.22,.51,p/.68) : Mix(.51,-Backstep(.78),rebound);
                        double up=.13+(rebound<0 ? .28*Arc(p/.68) : .97*Arc(rebound));
                        show(3,Cel.Ball,s*x,up,.3*Leave(rebound),false);
                    }
                    Hero(p<.36 ? Cel.Kick : p<.79 ? Cel.Stand : p<.97 ? Cel.Startle :
                        p<1.64 ? Cel.Crouch : p<2.4 ? Cel.Startle : Cel.Laugh,0,
                        Hop(p,1.64,.3,.06),s<0);
                    break;
                case Scene.Yrden:
                    if(p<2.98) show(2,Cel.Trap,.76*s,0,.94*Enter(p)*Leave(p-1.98),false);
                    if(p<3.8) show(3,p<2.4 ? Cel.Ghost : (Cel)((int)Cel.Hare+(p<2.9 ? 1 : 2)),s*Mix(.55,.76,Ease(p/.8)),
                        .1+.98*(1-Ease(p/.8))+.13*Math.Abs(Math.Sin(9*p)),.44*Enter(p)*Leave(p-2.8),s<0);
                    Hero(p<.8 ? Cel.Startle : p<2.4 ? Cel.Think : Cel.Laugh,0,0,s<0);
                    break;
                case Scene.Axii:
                    if(p<2.2) show(2,Cel.Halo,s*Mix(1.25,0,Ease(p/1.45)),.77+.16*Math.Sin(5*p),.51*Enter(p)*Leave(p-1.2),false);
                    Hero(p<.98 ? Cel.Stand : p<2 ? Cel.Yawn : Cel.Sleep,0,0,p<2 && s<0);
                    break;
            }
            return t<6.1;
        }
    }
}
