using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class ProcedureWindow
    {
        private const byte Seam=6, Drape=7, Fold=8, SkinShade=9, Skin=10, SkinLight=11,
            ClothDark=12, Cloth=13, ClothLight=14, BoneShade=15, BoneFace=16,
            Steel=17, Glove=18, GloveLight=19, Radiograph=20, GripShade=21, Spool=22, SpoolLip=23,
            AbsorbedBlood=35;

        private static Color32 Swatch(byte r,byte g,byte b) => new Color32 {r=r,g=g,b=b,a=255};
        private static readonly Color32[] WorkColors =
        {
            Swatch(21,32,33), Swatch(224,229,210), Swatch(249,187,100), Swatch(168,207,163),
            Swatch(139,64,55), Swatch(57,76,74), Swatch(90,114,102), Swatch(42,64,60),
            Swatch(48,72,65), Swatch(137,94,74), Swatch(196,146,109), Swatch(217,171,130),
            Swatch(118,132,124), Swatch(207,207,177), Swatch(246,238,203), Swatch(154,145,113),
            Swatch(242,223,177), Swatch(129,152,147), Swatch(89,135,128), Swatch(158,189,168),
            Swatch(31,47,49), Swatch(45,79,77), Swatch(148,107,73), Swatch(212,175,122),
            Swatch(77,59,50), Swatch(188,140,105), Swatch(209,162,124), Swatch(230,190,150),
            Swatch(139,100,87), Swatch(180,137,115), Swatch(223,208,170),
            Swatch(102,48,45), Swatch(165,62,52), Swatch(211,94,70), Swatch(170,103,83), Swatch(166,129,111),
            Swatch(149,100,77), Swatch(49,90,109), Swatch(87,155,175), Swatch(172,215,224),
            Swatch(105,75,109), Swatch(167,119,177), Swatch(224,193,222), Swatch(222,207,178), Swatch(246,237,211),
            Swatch(65,104,91), Swatch(128,169,140), Swatch(186,211,173),
            Swatch(255,219,51) // GuideYellow, matches BedsideHighlightInk
        };

        // Side profiles show the length of the limb for alignment and surface work.
        // Each triplet is (longitudinal position, upper edge, lower edge), in procedure pixels.
        private static readonly int[] FootProfile = {-145,-83,28,-100,-80,33,-75,-63,42,-53,-43,42,
            -36,-28,32,-12,-19,23,11,-14,19,34,-11,20,57,-9,18,76,-7,12,82,-3,5};
        private static readonly int[] HandProfile = {-150,-24,30,-84,-20,25,-57,-17,19,-38,-22,22,
            -18,-26,34,-3,-23,41,8,-16,40,12,-15,29,21,-19,23,46,-19,19,63,-17,14,77,-12,7,81,-7,2};
        private static readonly int[] ThighProfile = {-155,-46,55,-95,-44,53,-40,-35,42,4,-31,37,
            48,-31,29,84,-24,26,106,-17,18,147,-14,17};
        private static readonly int[] ArmProfile = {-152,-35,40,-96,-37,39,-53,-32,34,-19,-27,31,
            21,-23,25,61,-19,16,94,-13,14,109,-14,18,145,-13,16};
        private static readonly int[] LegProfile = {-153,-32,37,-107,-32,43,-73,-37,45,-35,-32,38,
            9,-25,29,49,-19,20,90,-12,16,115,-12,18,145,-10,14};
        private static readonly int[] TorsoProfile = {-110,-54,41,-75,-68,59,-42,-64,63,4,-57,59,
            52,-52,54,76,-38,45,92,-14,23};
        private static readonly int[] DebrisPalm = {16,94,28,80,58,59,75,56,87,45,98,44,102,50,
            99,60,113,47,124,44,130,50,125,61,145,51,155,51,158,58,151,67,165,62,175,63,
            178,70,169,82,155,94,154,110,163,102,174,97,181,100,182,107,170,128,151,143,
            127,150,104,151,77,142,58,143,33,157,16,158};
        private readonly int[] upperEdge=new int[Width], lowerEdge=new int[Width];
        private readonly int[] crossings=new int[48];
        private void DrawWorkSurface(ProcedureGesture g)
        {
            SolidRect(0,0,Width,Height,Drape);
            // Folded margins and stitched corners frame the field even over a busy patient or light uniform.
            SolidRect(1,1,Width-2,5,Seam);
            SolidRect(2,Height-6,Width-4,5,ToolFace);
            for (int seamY=12;seamY<Height-9;seamY+=4)
            {
                Line(4,seamY,4,seamY+1,Seam);
                Line(315,seamY,315,seamY+1,Seam);
            }
            Line(8,8,56,36,Fold); Line(8,10,42,31,Fold);
            Line(312,187,279,169,Fold); Line(312,183,291,172,Fold);
            Outline(0,0,Width,Height,0);
            if (g.IsCoreProcedure) return;
            bool scan=g.Treatment==PartTreatment.Splint || g.Treatment==PartTreatment.Reduce;
            int x=150,y=100;
            if (g.IsWoundCare) { x=ProcedureGesture.PadX; y=ProcedureGesture.PadY; }
            if (g.Treatment==PartTreatment.ChestDrain) { x=ProcedureGesture.DrainGuideX; y=ProcedureGesture.DrainGuideY; }
            if (g.Treatment==PartTreatment.CollectChemistrySample) { x=ProcedureGesture.SampleContactX; y=ProcedureGesture.SampleY; }
            if (g.Treatment==PartTreatment.SecureFragment) { x=ProcedureGesture.ForeignBodyX; y=ProcedureGesture.ForeignBodyContactY; }
            if (g.Treatment==PartTreatment.Reduce) { x=(int)ProcedureGesture.SocketX; y=(int)ProcedureGesture.SocketY; }
            if (UsesLimbSection(g))
            {
                y=DrawLimbSection(g);
            }
            else if (g.CollectingDebris)
            {
                if (!DrawAnatomy(g.Part,x,y,false,debris:true))
                {
                    FillShape(DebrisPalm,1,3,SkinShade); FillShape(DebrisPalm,0,0,Skin); Shape(DebrisPalm,0,0,SkinShade,false);
                    Line(101,63,69,89,SkinShade); Line(124,62,91,89,SkinShade); Line(149,69,117,96,SkinShade);
                    Line(154,110,142,126,SkinShade); Line(86,108,105,115,SkinLight);
                }
            }
            else if (!DrawAnatomy(g.Part,x,y,scan)) DrawSiteSkin(g.Part,x,y,scan);
            DrawWoundArt(g,x,y);
        }

        private void DrawSiteSkin(BodyPart part,int cx,int cy,bool scan)
        {
            bool foot=part==BodyPart.LeftFoot || part==BodyPart.RightFoot;
            bool hand=part==BodyPart.LeftHand || part==BodyPart.RightHand;
            var section=part switch
            {
                BodyPart.LeftFoot or BodyPart.RightFoot => FootProfile,
                BodyPart.LeftHand or BodyPart.RightHand => HandProfile,
                BodyPart.LeftThigh or BodyPart.RightThigh => ThighProfile,
                BodyPart.LeftLowerLeg or BodyPart.RightLowerLeg => LegProfile,
                BodyPart.Chest or BodyPart.Abdomen or BodyPart.Head => TorsoProfile,
                _ => ArmProfile
            };
            bool mirror=part is BodyPart.LeftFoot or BodyPart.LeftHand or BodyPart.LeftThigh or
                BodyPart.LeftUpperArm or BodyPart.LeftForearm or BodyPart.LeftLowerLeg;
            for (int x=0;x<Width;x++) { upperEdge[x]=Height; lowerEdge[x]=-1; }
            for (int i=0;i<section.Length-3;i+=3)
            {
                int a=section[i],b=section[i+3];
                for (int u=a;u<=b;u++)
                {
                    int x=cx+(mirror ? -u : u);
                    if (x<7 || x>=Width-7) continue;
                    int top=cy+section[i+1]+(u-a)*(section[i+4]-section[i+1])/(b-a);
                    int bottom=cy+section[i+2]+(u-a)*(section[i+5]-section[i+2])/(b-a);
                    top=Math.Max(7,top); bottom=Math.Min(Height-8,bottom);
                    upperEdge[x]=top; lowerEdge[x]=bottom;
                    for (int y=top;y<=bottom;y++)
                    {
                        int depth=(y-top)*100/Math.Max(1,bottom-top);
                        byte color=scan ? (depth<2 || depth>96 ? Seam : Radiograph) :
                            depth<3 || depth>94 ? (byte)0 : depth>78 ? SkinShade : depth>13 && depth<29 ? SkinLight : Skin;
                        Dot(x,y,color);
                    }
                }
            }
            if (scan) return;
            int sign=mirror ? -1 : 1;
            void crease(int a,int b,int c,int d) => Line(cx+sign*a,cy+b,cx+sign*c,cy+d,SkinShade);
            if (foot)
            {
                crease(-56,3,-50,10); crease(-50,10,-39,9); crease(-35,-12,-18,-1);
                crease(61,0,70,0); crease(69,5,78,5); crease(48,7,58,10);
            }
            else if (hand)
            {
                crease(-54,-9,-47,8); crease(-48,1,-43,12); crease(-10,15,5,28);
                crease(23,-7,69,-7); crease(23,3,68,3); crease(25,11,51,12);
            }
            else { crease(-63,17,-46,19); crease(69,-8,81,-5); }
        }

        private void FillShape(int[] shape,int ox,int oy,byte color)
        {
            int top=shape[1],bottom=top;
            for (int i=3;i<shape.Length;i+=2) { top=Math.Min(top,shape[i]); bottom=Math.Max(bottom,shape[i]); }
            for (int y=top;y<=bottom;y++)
            {
                int n=0;
                for (int i=0,j=shape.Length-2;i<shape.Length;j=i,i+=2)
                {
                    int a=shape[j+1],b=shape[i+1];
                    if ((a>y)!=(b>y)) crossings[n++]=shape[j]+(y-a)*(shape[i]-shape[j])/(b-a);
                }
                Array.Sort(crossings,0,n);
                for (int i=0;i+1<n;i+=2)
                    for (int x=crossings[i];x<=crossings[i+1];x++) Dot(ox+x,oy+y,color);
            }
        }

        // Indexed sprites use the same top-left coordinates as the gesture surface.
        private void Stamp(byte[] stamp,int width,int x,int y)
        {
            for(int i=0;i<stamp.Length;i++)
                if(stamp[i]!=255) Dot(x+i%width,y+i/width,stamp[i]);
        }

        private void DrawFragment(int[] shape,int x,int y)
        {
            if (shape==Proximal) Stamp(CpLeft,65,x-39,y-17);
            else Stamp(CpRight,67,x-27,y-17);
            Line(x-11,y-3,x+9,y-3,ClothLight);
        }

        private static readonly int[] Proximal = {-38,-10,-35,-14,-28,-15,-23,-11,-18,-7,-8,-6,10,-7,19,-8,
            24,-6,18,-2,24,1,20,4,24,7,13,6,-7,5,-17,8,-24,13,-31,14,-37,10,-37,4,-33,0,-38,-5};
        private static readonly int[] Distal = {-20,-7,-12,-6,7,-6,18,-8,23,-13,29,-16,36,-13,39,-9,
            38,-4,34,0,38,4,37,10,31,14,24,13,19,9,8,6,-11,5,-20,7,-24,4,-20,1,-26,-2};

        private void DrawFixation(ProcedureGesture g,int left,int right,int y)
        {
            if (!g.FirstAligned) { Shape(Proximal,left,y,2,true); Shape(Proximal,left,y+1,2,true); }
            if (!g.SecondAligned) { Shape(Distal,right,y,2,true); Shape(Distal,right,y+1,2,true); }
            DrawFragment(Proximal,Round(g.FirstX),Round(g.FirstY));
            DrawFragment(Distal,Round(g.SecondX),Round(g.SecondY));
            bool ready=g.FirstAligned && g.SecondAligned;
            int x=Round(g.PlateX),py=Round(g.PlateY);
            if (ready) { Corners((int)ProcedureGesture.PlateTargetX,y,14); Line(left+14,y-10,right-13,y-10,2,true); }
            Stamp(CpPlate,39,x-19,py-11);
        }

        private static readonly int[] RollHand={3,2,7,-7,11,-8,14,-4,16,-4,19,0,20,6,29,12,24,20,12,16,8,11,2,9};

        private void DrawLimbDressing(ProcedureGesture g,double claspProgress)
        {
            int cx=(int)ProcedureGesture.WrapX,cy=(int)ProcedureGesture.WrapY;
            bool section=UsesLimbSection(g);
            DrawWrapTrack(g);
            DrawWrapPullGuide(g);
            int required=g.WrapLayersRequired, applied=g.WrapLayersApplied;
            double current=Math.Max(0,Math.Min(1,g.WrapProgress*required-applied));
            double angle=g.WrapAngle;
            double rollRadius=WrapDisplayRadius(g);
            int rx=cx+Round(rollRadius*Math.Cos(angle)), ry=cy+Round(rollRadius*Math.Sin(angle));
            var active=WrapMaterial(g);
            if (section)
            {
                var join=DrawSectionWinding(g,rx,ry,current,claspProgress>=0);
                DrawGauzeRoll(rx,ry,g.WrapRollLayersRemaining,g.Dragging,active);
                if (claspProgress>=0)
                    claspPosition=DrawWrapClasp(g,rx,ry,join,claspProgress);
                return;
            }
            const int advance=14;
            int first=cx-(required-1)*advance/2;
            bool winding=applied<required && current>0;
            int windingX=first+(winding ? applied : Math.Max(0,applied-1))*advance;
            double contactAngle=ClothContactAngle(g);
            bool behind=Math.Cos(contactAngle)<0;
            double freeArc=(g.WrapClothAngle-contactAngle)*g.WrapDirection;
            double laidArc=winding ? Math.Abs(g.PartialTurn)-freeArc : applied>0 ? ProcedureGesture.FullTurn : 0;
            var contact=GauzePassJoin(windingX,contactAngle,g.WrapDirection).TurnTowardRoll(rx,ry,laidArc);
            for (int i=0;i<applied;i++)
                DrawGauzePass(first+i*advance,WrapMaterial(g,i));
            if (winding) DrawGauzePass(windingX,active,g,freeArc,behind ? null : contact);
            if (!behind && laidArc>0)
            {
                double visibleAngle=Math.Asin(Math.Sin(contactAngle));
                double behindEdge=Math.PI/2+g.WrapDirection*visibleAngle;
                double leadAngle=contactAngle-g.WrapDirection*Math.Min(Math.Min(.18,laidArc),behindEdge);
                var lead=GauzePassJoin(windingX,leadAngle,g.WrapDirection);
                DrawClothPanel(lead.Inner,lead.Outer,contact.Outer,contact.Inner,
                    winding ? active : WrapMaterial(g,applied-1),lead.PatternAt,contact.PatternAt,true,
                    lanes:LongitudinalClothWidth);
            }
            int? remainder=g.WrapRollLayersRemaining;
            if (claspProgress<0 && remainder!=0 && (current>0 || g.Dragging))
                DrawClothTail(contact,rx,ry,active,ClothSag(g),behind,LongitudinalRollWidth);
            DrawGauzeRoll(rx,ry,remainder,g.Dragging,active);
            if (claspProgress>=0)
                claspPosition=DrawWrapClasp(g,rx,ry,contact,claspProgress,behind,LongitudinalRollWidth);
        }

        private static int StockRadius(int remaining) => 4+Round(remaining*10.0/ProcedureGesture.LayersPerRoll);

        private void DrawGauzeRoll(int rx,int ry,int? remainder,bool held,BandageCloth cloth)
        {
            int left=Math.Max(0,Math.Min(ProcedureGesture.LayersPerRoll,remainder.GetValueOrDefault()));
            int outer=remainder.HasValue ? StockRadius(left) : 10;
            int hx=rx+outer-9;
            if (held)
            {
                FillShape(RollHand,hx,ry,Glove); Shape(RollHand,hx,ry,GripShade,false);
                Line(hx+8,ry-5,hx+12,ry-2,GloveLight); Line(hx+15,ry+2,hx+18,ry+6,GloveLight);
                Line(hx+11,ry+2,hx+16,ry+5,GripShade); Line(hx+14,ry+5,hx+17,ry+8,GripShade);
                Line(hx+21,ry+10,hx+17,ry+16,GripShade);
            }
            // Show the width of the roll behind its circular face. Its hollow centre
            // remains on the same pickup point as the spool loses diameter.
            Disc(rx-8,ry+2,outer+1,0);
            for (int row=-outer;row<=outer;row++)
            {
                int side=Round(Math.Sqrt(outer*outer-row*row));
                byte ink=left==0 && remainder.HasValue ? Spool : row>outer*.5 ? cloth.Edge :
                    row<-outer*.50 ? cloth.Light : cloth.Weave(row+outer,3);
                Line(rx-8-side,ry+2+row,rx-side,ry+row,ink);
            }
            Disc(rx,ry+1,outer+1,0);
            if (remainder.HasValue)
            {
                if (left>0)
                {
                    Disc(rx,ry,outer,cloth.Edge); Disc(rx,ry-1,outer-1,cloth.Face);
                    for (int layer=1;layer<=left;layer++)
                    {
                        int r=StockRadius(layer)-1;
                        Arc(rx,ry,r,185+layer*9,345+layer*9,cloth.Light);
                        Arc(rx,ry,r,30+layer*6,143+layer*6,cloth.Edge);
                    }
                }
                // The same hollow tube shows through the center of full stock and remains when it is exhausted.
                Disc(rx,ry,4,Spool); Arc(rx,ry,4,186,304,SpoolLip);
                Line(rx+2,ry+2,rx+3,ry+1,SpoolLip); Disc(rx,ry,2,0);
            }
            else
            {
                // Case-issued material has no stock ledger. A bound blue-green center identifies that roll.
                Disc(rx,ry,outer,cloth.Edge); Disc(rx-1,ry-1,outer-2,cloth.Face);
                Arc(rx-1,ry-1,7,192,332,cloth.Light); Arc(rx,ry,7,26,145,cloth.Edge);
                Disc(rx,ry,4,Glove); Line(rx-3,ry-2,rx+3,ry-2,GloveLight); Disc(rx,ry,2,0);
            }
            // Preserve the existing tension join, hollow pickup and per-layer ink.
            // Only the bevel of the near rim is shaded by the model.
            if (outer>5)
                for(int dy=-outer;dy<=outer;dy++)
                    for(int dx=-outer;dx<=outer;dx++)
                    {
                        int distance=dx*dx+dy*dy;
                        if(distance<(outer-1)*(outer-1) || distance>outer*outer) continue;
                        byte sample=CpRoll[(14+Round(14.0*dy/outer))*29+14+Round(14.0*dx/outer)];
                        if (sample!=255) Dot(rx+dx,ry+dy,dy<0 && sample!=0 ? cloth.Light : cloth.Edge);
                    }
            // The pickup stays the same size from a full roll to its empty tube.
            Arc(rx,ry,14,202,235,2); Arc(rx,ry,14,28,61,2);
            if (held)
            {
                // The thumb overlaps the near cheek of the roll; the fingers curl around its far rim.
                Disc(hx+5,ry+5,3,GripShade); Disc(hx+6,ry+4,3,GloveLight);
                Line(hx+6,ry+4,hx+12,ry+8,Glove); Line(hx+6,ry+5,hx+11,ry+8,Glove);
            }
        }

        private static int GauzeOffset(double depth) => Round(12*(depth-.5)+3*Math.Sin(Math.PI*depth));

        private BandageJoin GauzePassJoin(int center,double angle,int direction)
        {
            const int halfWidth=LongitudinalClothWidth/2;
            double depth=(1+Math.Sin(angle))*.5;
            int x=center+GauzeOffset(depth);
            int left=x-halfWidth,right=x+halfWidth;
            float SurfaceY(int col) => (float)(upperEdge[col]+(lowerEdge[col]-upperEdge[col])*depth);
            var inner=new Vector2(left-.5f,SurfaceY(left));
            var outer=new Vector2(right+.5f,SurfaceY(right));
            return new BandageJoin(inner,outer,Math.Cos(angle)<0 ? -direction : direction,Round(SurfaceY(x)),true);
        }

        private static byte LongitudinalClothInk(BandageCloth cloth,int lane,int along) => lane==0 ? cloth.Edge :
            lane==LongitudinalClothWidth-1 || (along+2*(lane-LongitudinalClothWidth/2))%19==0 ?
                cloth.Light : cloth.Weave(lane,along);

        private void DrawGauzePass(int center,BandageCloth cloth,ProcedureGesture partial=null,double freeArc=0,
            BandageJoin? join=null)
        {
            const int halfWidth=LongitudinalClothWidth/2;
            for (int x=center-halfWidth-9;x<=center+halfWidth+9;x++)
            {
                int top=upperEdge[x],bottom=lowerEdge[x];
                for (int y=top;y<=bottom;y++)
                {
                    double depth=(y-top)/(double)Math.Max(1,bottom-top);
                    if (partial!=null && !SeatedWrapCovers(partial,Math.Asin(depth*2-1),freeArc,y*Width+x,join)) continue;
                    int offset=GauzeOffset(depth);
                    int across=x-center-offset;
                    if (Math.Abs(across)>halfWidth) continue;
                    byte c=LongitudinalClothInk(cloth,across+halfWidth,y);
                    byte under=pixels[y*Width+x];
                    if (woundSeverity>0 && (under is DryCut or Blood or WetBlood) && (x+y)%4!=0) c=AbsorbedBlood;
                    Dot(x,y,c);
                }
            }
        }
    }
}
