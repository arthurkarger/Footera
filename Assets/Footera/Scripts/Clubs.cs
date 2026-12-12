using System;
using System.Numerics;

namespace Footera
{
    public enum GamePlan { Balanced, Possession, HighPress, Counter, Compact }
    public enum Formation { FourFourTwo, FourThreeThree, DoublePivot, ThreeFiveTwo, ThreeFourTwoOne }
    public enum Pattern { Plain, Stripes, Hoops, Sleeves, Band, Tricolour, Centre }

    // RGB, independent of display colour space. Both the preview and the skinned
    // match mesh use the very same strip. The accent also colours the collar.
    public readonly struct Strip
    {
        public readonly int Shirt, Accent, Shorts, Socks, Trim;
        public readonly Pattern Pattern;
        public Strip(int shirt,int accent,int shorts,int socks,Pattern pattern=Pattern.Plain,int trim=-1)
        {
            Shirt=shirt; Accent=accent; Shorts=shorts; Socks=socks;
            Pattern=pattern; Trim=trim<0?accent:trim;
        }
    }

    public sealed class Club
    {
        public readonly string Code, Name, League, ShapeName, StyleName, Rating, Description;
        public readonly int Ovr, Badge;
        public readonly GamePlan Style;
        public readonly Formation Shape;
        public readonly Strip Home, Away, Keeper;
        internal readonly float Skill;
        internal Club(string code,string name,string league,int badge,int ovr,Formation shape,GamePlan style,
            Strip home,Strip away,int keeper)
        {
            if(ovr<1 || ovr>99) throw new ArgumentOutOfRangeException(nameof(ovr));
            Code=code; Name=name; League=league; Badge=badge; Ovr=ovr; Rating=ovr.ToString();
            Shape=shape; Style=style; Home=home; Away=away;
            Keeper=new Strip(keeper,0x18202A,keeper,keeper);
            ShapeName=shape==Formation.FourFourTwo?"4-4-2":shape==Formation.FourThreeThree?"4-3-3":
                shape==Formation.ThreeFiveTwo?"3-5-2":shape==Formation.ThreeFourTwoOne?"3-4-2-1":"4-2-3-1";
            StyleName=style==GamePlan.Possession?"Posse de bola":style==GamePlan.HighPress?"Pressão alta":
                style==GamePlan.Counter?"Contra-ataque":style==GamePlan.Compact?"Bloco compacto":"Equilibrado";
            Description=ShapeName+"    /    "+StyleName;
            // Keep the ends playable while providing useful resolution in the club range.
            Skill=ovr<65?.205f*ovr/65:ovr>90?.795f+.205f*(ovr-90)/9:.205f+.59f*(ovr-65)/25;
        }

#if UNITY_EDITOR
        public Club WithTestRating(int rating) =>
            new Club(Code,Name,League,Badge,rating,Shape,Style,Home,Away,Keeper.Shirt);
#endif
        internal bool ThreeBack => Shape==Formation.ThreeFiveTwo || Shape==Formation.ThreeFourTwoOne;
        public string Role(int slot)
        {
            if(slot==0) return "Goleiro";
            if(slot<4) return slot==1 && !ThreeBack?"Lateral":"Zagueiro";
            if(slot==4) return ThreeBack?(Shape==Formation.ThreeFiveTwo?"Volante":"Meia"):"Lateral";
            if(slot==5 || slot==8) return ThreeBack?"Ala":Shape==Formation.FourFourTwo?"Meia":"Ponta";
            if(slot==6 || slot==7) return Shape==Formation.DoublePivot?"Volante":"Meia";
            return slot==10 && Shape!=Formation.FourFourTwo && Shape!=Formation.ThreeFiveTwo?"Meia":"Atacante";
        }

        // Local depths and channels. Slot 9 always takes kick-off. Wide players
        // keep slots 5 and 8 for the existing crossing and restart routines.
        internal Vector2 Anchor(int slot)
        {
            switch(slot)
            {
                case 0:return new Vector2(-49,0);
                case 1:case 2:case 3:case 4:
                    if(!ThreeBack) return new Vector2(slot==1 || slot==4?-24:-30,(slot-2.5f)*14);
                    if(slot==4) return Shape==Formation.ThreeFiveTwo?new Vector2(-16,0):new Vector2(5,-8);
                    return new Vector2(-30,(slot-2)*13);
                case 5:case 8:
                    return new Vector2(ThreeBack?-11:Shape==Formation.FourThreeThree?10:
                        Shape==Formation.FourFourTwo?-8:3,slot==5?-23:23);
                case 6:case 7:
                    return new Vector2(Shape==Formation.DoublePivot?-14:-8,slot==6?-7:7);
                case 9:return new Vector2(14,Shape==Formation.ThreeFiveTwo || Shape==Formation.FourFourTwo?-7:0);
                default:return Shape==Formation.FourThreeThree?new Vector2(-17,0):
                    Shape==Formation.DoublePivot?new Vector2(5,0):new Vector2(ThreeBack?6:12,8);
            }
        }
    }

    public static class Clubs
    {
        const string BR="Brasil  /  Série A", EN="Inglaterra  /  Premier League", ES="Espanha  /  LaLiga",
            DE="Alemanha  /  Bundesliga", FR="França  /  Ligue 1";
        const int W=0xF6F6F3,K=0x151820,N=0x132445,R=0xD71C32,Y=0xFFD329,
            O=0xFE8126,L=0xACE444,G=0x40CD71;
        const Formation Pivot=Formation.DoublePivot, F433=Formation.FourThreeThree, F442=Formation.FourFourTwo;
        const GamePlan Pass=GamePlan.Possession, Press=GamePlan.HighPress, Break=GamePlan.Counter, Block=GamePlan.Compact;
        static Strip S(int shirt,int accent,int shorts,int socks,Pattern pattern=Pattern.Plain,int trim=-1)
            => new Strip(shirt,accent,shorts,socks,pattern,trim);

        // Keep league groups adjacent. Codes and badge cells are stable across reordering.
        static readonly Club[] data={
            new Club("FLA","Flamengo",BR,0,84,F433,Pass,S(R,K,W,K,Pattern.Hoops),S(W,R,K,W,Pattern.Band,K),O),
            new Club("PAL","Palmeiras",BR,1,82,Formation.ThreeFiveTwo,Break,S(0x006343,W,W,0x006343,Pattern.Plain,R),S(W,0x006343,0x006343,W),R),
            new Club("FLU","Fluminense",BR,2,78,Pivot,Pass,S(0x761639,0x11654F,W,W,Pattern.Tricolour,W),S(W,0x761639,0x761639,0x761639,Pattern.Plain,0x11654F),L),
            new Club("SAN","Santos",BR,3,76,F433,Break,S(W,K,W,W),S(K,W,K,K,Pattern.Stripes),0x646C7B),
            new Club("SAO","São Paulo",BR,4,75,Pivot,Block,S(W,R,W,W,Pattern.Band,K),S(R,K,K,K,Pattern.Tricolour,W),Y),
            new Club("COR","Corinthians",BR,5,74,Pivot,Pass,S(W,K,K,W),S(K,W,W,K),Y),
            new Club("GRE","Grêmio",BR,6,72,Pivot,Break,S(0x29A7E5,K,K,W,Pattern.Tricolour,W),S(W,0x29A7E5,W,W,Pattern.Plain,K),O),
            new Club("CHA","Chapecoense",BR,7,65,F442,Block,S(0x168649,W,0x168649,0x168649),S(W,0x168649,W,W),0x851839),
            new Club("ARS","Arsenal",EN,8,90,Pivot,Press,S(R,W,W,R,Pattern.Sleeves),S(N,Y,N,N),0x8A98A5),
            new Club("MCI","Manchester City",EN,9,89,Pivot,Pass,S(0x76C8F3,W,W,0x76C8F3),S(K,0xFFDE83,K,K),G),
            new Club("LIV","Liverpool",EN,10,87,Pivot,Press,S(0xC41435,W,0xC41435,0xC41435),S(W,0x751332,W,W),G),
            new Club("CHE","Chelsea",EN,11,84,Pivot,Pass,S(0x1349C5,Y,0x1349C5,W),S(K,0xE3BE73,K,K),0x236A72),
            new Club("BAR","Barcelona",ES,12,92,Pivot,Press,S(0x1545A8,0xAD163E,0x142E72,0x142E72,Pattern.Stripes,Y),S(0x643588,0xE1BC6C,K,0x643588),0x41CD79),
            new Club("RMA","Real Madrid",ES,13,90,Pivot,Break,S(W,0xF390AE,W,W),S(0x123E31,0xCBEEBE,0x123E31,0x123E31),K),
            new Club("ATM","Atlético de Madrid",ES,14,85,F442,Block,S(R,W,0x193780,R,Pattern.Stripes,N),S(K,L,K,K),Y),
            new Club("BET","Real Betis",ES,15,79,Pivot,Pass,S(0x15945B,W,W,0x15945B,Pattern.Stripes),S(0x103C34,0x91DE83,0x103C34,0x103C34),K),
            new Club("BAY","Bayern de Munique",DE,16,89,Pivot,Press,S(0xDC1033,W,R,R),S(W,N,W,W,Pattern.Plain,R),G),
            new Club("BVB","Borussia Dortmund",DE,17,84,Formation.ThreeFourTwoOne,Break,S(Y,K,K,Y),S(K,Y,K,K),R),
            new Club("PSG","Paris Saint-Germain",FR,18,91,F433,Pass,S(0x123CA2,R,0x123CA2,0x123CA2,Pattern.Centre,W),S(W,N,W,W,Pattern.Plain,R),K),
            new Club("OM","Marseille",FR,19,80,Pivot,Press,S(W,0x00A6DD,W,0x00A6DD),S(0x084D71,0x77DCF5,0x084D71,0x084D71),Y)
        };
        public static int Count => data.Length;
        public static Club At(int index) => data[index];
        public static int Find(string code)
        {
            for(int i=0;i<Count;i++) if(data[i].Code==code) return i;
            return -1;
        }
        public static int Cycle(int index,int direction,bool league)
        {
            int next=index;
            do next=(next+direction+Count)%Count;
            while(next!=index && (data[next].League==data[index].League)==league);
            if(league) while(next>0 && data[next-1].League==data[next].League) next--;
            return next;
        }
    }
}
