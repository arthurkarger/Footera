using System;
using System.Numerics;

namespace Footera
{
    public enum KickType { None, Pass, Through, Loft, Shot, HighPass, Driven, Cross, LowCross, ThroughLoft }

    internal struct KickIntent
    {
        public KickType Type;
        public int Player;
        public Vector2 Aim;
        public float Power, ContactIn;
        public bool Low, Finesse, Chip, SuperShot;
        float expires;

        public void Read(Commands c,Vector2 stick,int owner,int receiver,float flightLeft,float dt)
        {
            if(Type!=KickType.None)
            {
                ContactIn-=dt;
                expires-=dt;
                if(expires<=0 || Player!=(owner>=0?owner:receiver)) this=default;
            }
            KickType next=c.Requested;
            if(next!=KickType.None)
            {
                Type=next;
                Player=owner>=0?owner:receiver;
                Aim=stick;
                Power=c.ShotPower; Low=c.LowShot; Finesse=c.Finesse; Chip=c.Chip; SuperShot=c.SuperShot;
                ContactIn=owner<0 || next==KickType.Shot?0:MatchTuning.PassPreparation;
                expires=owner<0?Math.Max(MatchTuning.Buffer,flightLeft+.15f):MatchTuning.Buffer;
            }
            else if(Type!=KickType.None && stick.LengthSquared()>.04f)
                Aim=stick;
        }
    }
}
