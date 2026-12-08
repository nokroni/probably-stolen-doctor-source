using System;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class ProcedureWindow
    {
        private const byte DryCut=31, Blood=32, WetBlood=33, ScrapedSkin=34;
        private int woundSeverity, woundMoisture;

        private bool ReadWoundArt(ClinicSession session,ProcedureGesture g)
        {
            bool woundProcedure=g.UsesWrap || g.IsWoundCare || g.Treatment==PartTreatment.SecureFragment;
            var injury=woundProcedure ? session.VisibleInjury(g.Part) : PartInjury.None;
            bool open=(injury & (PartInjury.Bleeding|PartInjury.Dressed))==PartInjury.Bleeding;
            int severity=open ? session.HeavyBleeding(g.Part) ? 2 : 1 : 0;
            int moisture=0;
            bool covered=session.DressingLayersApplied(g.Part)>0 || (g.UsesWrap && g.WrapLayersApplied>0);
            if (open && !g.HoldingPressure && !covered)
                moisture=((int)(session.View.Time*1.6)+(int)g.Part)%2+1;
            if (woundSeverity==severity && woundMoisture==moisture) return false;
            woundSeverity=severity;
            woundMoisture=moisture;
            return true;
        }

        private void WoundPixel(int x,int y,byte color)
        {
            if ((uint)x>=Width || (uint)y>=Height) return;
            int at=y*Width+x;
            byte under=pixels[at];
            // Keep the swatch on skin or on its previous pass. The section's bone and
            // cutaway, gaps between fingers, garments, tools, and field border stay intact.
            if (under is SkinShade or Skin or SkinLight or AnatomyOutline or AnatomySkin or AnatomyLight or AnatomyHighlight ||
                under>=DryCut && under<=ScrapedSkin) pixels[at]=color;
        }

        private void DrawWoundArt(ProcedureGesture g,int x,int y)
        {
            if (woundSeverity==0) return;
            if (g.CollectingDebris)
            {
                // Each pocket is fixed to the palm; lifting a chip reveals the shallow scrape underneath.
                for (int i=0;i<ProcedureGesture.DebrisCount;i++)
                {
                    int cx=ProcedureGesture.DebrisX[i], cy=ProcedureGesture.DebrisY[i];
                    bool removed=(g.DebrisRemoved & (1<<i))!=0;
                    int pocketSide=(i&1)==0 ? 1 : -1;
                    DrawScrape(cx,cy,pocketSide,removed ? 0 : woundMoisture);
                    DrawCut(cx,cy,11+i,pocketSide,true,removed ? 0 : woundMoisture);
                }
                return;
            }
            bool section=UsesLimbSection(g), palm=IsHand(g.Part);
            int half=section ? 7 : (palm ? 12 : 10)+(woundSeverity==2 ? 3 : 0);
            bool left=section ? IsLeftLimb(g.Part) :
                g.Part is BodyPart.LeftHand or BodyPart.LeftForearm or BodyPart.LeftThigh;
            int side=left ? -1 : 1;
            if (section && !IsFoot(g.Part))
            {
                DrawSectionCut(x,y,side);
                return;
            }
            if (palm && !section) DrawScrape(x,y,side,woundMoisture);
            DrawCut(x,y,half,side,!section,woundMoisture);
            if (section && woundSeverity==2 && woundMoisture>0) DrawDorsalBead(x,y,side);
        }

        private void DrawSectionCut(int cx,int cy,int side)
        {
            // Locate the dorsal skin separately in each column of the transverse face.
            // The cut hugs the rim even on the narrow palm and the sloping calf.
            for (int offset=-10;offset<=10;offset++)
            {
                int x=cx+side*offset, y=cy-8;
                while (y<cy+6 && pixels[y*Width+x] is Drape or Fold) y++;
                int width=10-Math.Abs(offset);
                byte wet=woundMoisture==0 ? DryCut : Blood;
                WoundPixel(x,y+1,DryCut);
                if (width>2)
                {
                    WoundPixel(x,y,wet);
                    WoundPixel(x,y+1,wet);
                }
                if (width>4) WoundPixel(x,y+2,woundMoisture==2 && offset<2 ? WetBlood : wet);
            }
            if (woundSeverity==2 && woundMoisture>0) DrawDorsalBead(cx,cy,side);
        }

        private void DrawScrape(int cx,int cy,int side,int moisture)
        {
            // A dragged edge scuffs skin on both sides of the chip. The blood strokes extend beyond the metal silhouette.
            for (int row=-6;row<=6;row++)
            {
                int reach=14-Math.Abs(row);
                int skew=-row/2;
                for(int i=-reach;i<=reach;i++)
                    if (row>-5 && row<5 || (i+row+24)%7<5)
                        WoundPixel(cx+side*(i+skew),cy+row,ScrapedSkin);
            }
            byte stain=moisture==0 ? DryCut : Blood;
            for(int i=0;i<11;i++)
            {
                int tip=cy+4-i/3;
                WoundPixel(cx-side*(17-i),tip,stain);
                if (i>1 && i<9) WoundPixel(cx-side*(17-i),tip+1,DryCut);
                WoundPixel(cx+side*(8+i),cy-4-i/4,DryCut);
                if (i<8) WoundPixel(cx+side*(8+i),cy-3-i/4,stain);
                if (i<6) WoundPixel(cx+side*(2+i),cy+8-i/3,stain);
            }
        }

        private void DrawDorsalBead(int x,int y,int side)
        {
            int bx=x+side*2;
            bool outside(int px,int py) => pixels[py*Width+px] is Drape or Fold;
            // Project each column onto the real skin edge. The instep slopes away from the
            // centre of the cut and the two feet slope in opposite directions.
            for (int offset=-7;offset<=7;offset++)
            {
                int px=bx+offset*side, top=y+3;
                if (px<1 || px>=Width-1 || y<16 || y+5>=Height) continue;
                while (top>y-8 && !outside(px,top-1)) top--;
                if (top<=y-8 || outside(px,top)) continue;
                byte ink=pixels[top*Width+px];
                if (ink is not (SkinShade or Skin or SkinLight or AnatomyOutline or AnatomySkin or AnatomyLight or
                    AnatomyHighlight or DryCut or Blood or WetBlood or ScrapedSkin)) continue;
                // A small bead needs a continuous skin surface on both sides.
                if (outside(px-1,top+2) || outside(px+1,top+2)) continue;
                int height=Math.Max(1,(woundMoisture==2 ? 6 : 5)-Math.Abs(offset+1)/2);
                for(int row=1;row<=height;row++)
                {
                    if (!outside(px,top-row)) break;
                    byte color=row==1 || row==height && Math.Abs(offset)>3 ? DryCut :
                        row>=height-1 && offset>=-3 && offset<=0 ? WetBlood : Blood;
                    Dot(px,top-row,color);
                }
            }
        }

        private void DrawCut(int cx,int cy,int half,int side,bool slanted,int moisture)
        {
            bool heavy=woundSeverity==2;
            for (int offset=-half;offset<=half;offset++)
            {
                int x=cx+side*offset;
                int y=cy+(slanted ? -offset/3 : 0)+(offset < -half/3 ? 1 : offset > half/3 ? -1 : 0);
                int extent=half-Math.Abs(offset);
                if (extent>1) WoundPixel(x,y+1,ScrapedSkin);
                if (slanted && extent>4 && (offset+half)%4<2) WoundPixel(x,y-2,ScrapedSkin);
                WoundPixel(x,y,DryCut);
                if (extent>2 && (heavy || (offset+half)%3!=0)) WoundPixel(x,y-1,moisture==0 ? DryCut : Blood);
                if (heavy && extent>4) WoundPixel(x,y+1,moisture==0 ? DryCut : Blood);
                if (moisture==2 && (offset==1 || offset==2 || heavy && offset==-half/2)) WoundPixel(x,y-1,WetBlood);
            }
            if (moisture==0) return;
            int bx=cx-side*(half/2), by=cy+(slanted ? half/6 : 0)+2;
            WoundPixel(bx,by,Blood);
            if (heavy) { WoundPixel(bx+side,by,Blood); WoundPixel(bx,by+1,moisture==2 ? WetBlood : Blood); }
        }
    }
}
