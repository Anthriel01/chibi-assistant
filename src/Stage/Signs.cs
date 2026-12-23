using System;

namespace Chibi
{
    internal sealed partial class Scenes
    {
        bool Signs(double t)
        {
            double s=Side;
            Cel sign=(Cel)((int)Cel.Aard+(Current-Scene.Aard));
            double approach=Ease(t/.86)*(1-Ease((t-5.12)/.98));
            Guest(sign,s*Mix(Math.Min(3.05,(s>0 ? Right : Left)+.75),1.54,approach),0,1.35,(s<0)!=(t>5.12));
            if(t<1.46) { Hero(t<.89 ? Waking(t,.89) : Cel.Wave,0,0,s<0);return true; }
            double p=t-1.46;
            switch(Current)
            {
                case Scene.Aard:
                    if(p<.96) show(2,Cel.Wind,s*Mix(1.1,-.7,p/.96),.24,.72,s<0);
                    double blow=Ease((p-.35)/.65)*(1-Ease((p-1.48)/1.35));
                    Hero(p<.5 ? Cel.Startle : p<1.1 ? Cel.Jump : p<1.48 ? Cel.Sit :
                        p<2.84 ? Run(t) : Cel.Pant,-s*Backstep(.76)*blow,.52*Arc((p-.4)/.72),p>=1.48 && p<2.84 ? s>0 : s<0);
                    break;
                case Scene.Igni:
                    Hero(p<1.8 ? Cel.Think : p<2.4 ? Cel.Startle : Cel.Cheer,0,0,s<0);
                    show(2,p<1.8 ? Cel.Candy : Cel.Toast,.64*s,.27+.06*Math.Sin(p*4),.68,s<0);
                    if(p>.1 && p<1.95) show(3,Cel.Fire,.99*s,.49,.54+.04*Math.Sin(p*20),s>0);
                    break;
                case Scene.Quen:
                    if(p<2.3) show(2,Cel.Shield,s*1.54,0,1.48,false);
                    if(p<2.1) show(3,Cel.Ball,s*Mix(.22,1.02,p<.82 ? p/.82 : 1-(p-.82)/1.28),
                        .13+.62*Arc(p<.82 ? p/.82 : (p-.82)/1.28),.33,false);
                    Hero(p<.45 ? Cel.Kick : p<1.32 ? Cel.Think : p<2.1 ? Cel.Startle : Cel.Crouch,0,0,s<0);
                    break;
                case Scene.Yrden:
                    if(p<2.98) show(2,Cel.Trap,.76*s,0,.94,false);
                    if(p<3.8) show(3,p<2.4 ? Cel.Ghost : (Cel)((int)Cel.Hare+(p<2.9 ? 1 : 2)),s*Mix(.05,.76,Ease(p/.8)),
                        .1+.49*(1-Ease(p/.8))+.13*Math.Abs(Math.Sin(9*p)),.44,s<0);
                    Hero(p<.8 ? Cel.Startle : p<2.4 ? Cel.Think : Cel.Laugh,0,0,s<0);
                    break;
                case Scene.Axii:
                    if(p<2.2) show(2,Cel.Halo,s*Mix(1.1,0,Ease(p/1.45)),.77+.16*Math.Sin(5*p),.51,false);
                    Hero(p<.98 ? Cel.Think : p<2 ? Cel.Yawn : Cel.Sleep,0,0,p<2 && s<0);
                    break;
            }
            return t<6.1;
        }
    }
}
