using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class ProcedureWindow
    {
        private const int SectionWidth=128, SectionHeight=80;
        private const int SectionFirstDepth=-5, SectionLayerOverlap=4;
        internal const int SectionRollRadius=70;
        private const int SectionX=(int)ProcedureGesture.WrapX, SectionY=(int)ProcedureGesture.WrapY;
        private const int SectionLeft=SectionX-SectionWidth/2, SectionTop=SectionY-SectionHeight/2-4;
        private readonly byte[] sectionFace=new byte[SectionWidth*SectionHeight];
        private readonly int[] rim=new int[360];
        private readonly double[] supportAngles=new double[91];
        private readonly List<(int pixel,int depth,int angle)> bandPixels=new List<(int,int,int)>();
        private readonly sbyte[] bandDepth=new sbyte[Width*Height];
        private static readonly double[] SectionCos=new double[360], SectionSin=new double[360];
        private byte[] lastSectionArt;
        private BodyPart sectionPart;

        private readonly struct SectionBoneShape
        {
            internal readonly int X, Y, Width, Height;
            internal SectionBoneShape(int x,int y,int width,int height) =>
                (X,Y,Width,Height)=(x,y,width,height);
        }

        private readonly struct LimbProfile
        {
            internal readonly int Width, Height, Slope;
            internal readonly SectionBoneShape[] Bones;
            internal LimbProfile(int width,int height,int slope,params SectionBoneShape[] bones) =>
                (Width,Height,Slope,Bones)=(width,height,slope,bones);
        }

        private static readonly LimbProfile UpperArmCut = new LimbProfile(41,28,-4,
            new SectionBoneShape(-3,1,10,8));
        private static readonly LimbProfile ForearmCut = new LimbProfile(40,23,4,
            new SectionBoneShape(-13,1,9,7),new SectionBoneShape(11,4,7,6));
        private static readonly LimbProfile PalmCut = new LimbProfile(49,20,3,
            new SectionBoneShape(-27,1,6,4),new SectionBoneShape(-13,0,6,5),
            new SectionBoneShape(1,-1,6,5),new SectionBoneShape(14,0,5,4),new SectionBoneShape(26,1,5,4));
        private static readonly LimbProfile ThighCut = new LimbProfile(51,34,-4,
            new SectionBoneShape(1,4,13,11));
        private static readonly LimbProfile LowerLegCut = new LimbProfile(40,32,7,
            new SectionBoneShape(-6,-7,11,10),new SectionBoneShape(16,5,6,7));

        private static bool IsLeftLimb(BodyPart part) => part is BodyPart.LeftUpperArm or BodyPart.LeftForearm or
            BodyPart.LeftHand or BodyPart.LeftThigh or BodyPart.LeftLowerLeg or BodyPart.LeftFoot;

        private static bool UsesLimbSection(ProcedureGesture gesture) =>
            (gesture.UsesWrap && gesture.Part is >=BodyPart.RightUpperArm and <=BodyPart.LeftFoot) ||
            (gesture.IsWoundCare && IsFoot(gesture.Part));

        static ProcedureWindow()
        {
            for (int d=0;d<360;d++)
            {
                SectionCos[d]=Math.Cos(d*Math.PI/180);
                SectionSin[d]=Math.Sin(d*Math.PI/180);
            }
        }

        // Keep the wrap usable while the retail mod loader finishes registering its atlas.
        private static byte SectionPlaceholder(int x,int y)
        {
            double u=(x-SectionWidth*.50)/(SectionWidth*.47), v=(y-SectionHeight*.55)/(SectionHeight*.36);
            double radius=u*u+v*v;
            if (radius>1) return 0;
            if (radius>.86) return AnatomyLight;
            for (int j=0;j<5;j++)
            {
                int dx=x-(int)(SectionWidth*(.18+j*.15)), dy=y-(int)(SectionHeight*(.58-j*.033));
                if (dx*dx+dy*dy<21) return SectionBone;
            }
            return SectionTissue;
        }

        private static void SectionWindingInput(ref double x,ref double y)
        {
            double dx=x-SectionX,dy=y-SectionY;
            double radius=Math.Sqrt(dx*dx+dy*dy);
            if (radius<=0) return;
            // Magnify the working gap between the parked spool and the tension guide.
            // Preserve the radial motion so a sweep through the gap leaves the strip loose.
            double mapped=radius<=55 ? radius*51.7/55 : radius<=SectionRollRadius ?
                51.7+(radius-55)*(ProcedureGesture.WrapRadius-51.7)/(SectionRollRadius-55) :
                radius-SectionRollRadius+ProcedureGesture.WrapRadius;
            x=SectionX+dx*mapped/radius;
            y=SectionY+dy*mapped/radius;
        }

        private static double WrapDisplayRadius(ProcedureGesture gesture)
        {
            const double rollLeftClearance = 23, handRightClearance = 35, verticalClearance = 21;
            double radius=WrapDisplayRadius(gesture,gesture.WrapRollRadius);
            double across=Math.Cos(gesture.WrapAngle), rise=Math.Abs(Math.Sin(gesture.WrapAngle));
            double maxAcross=across<0 ? ProcedureGesture.WrapX-rollLeftClearance :
                ProcedureGesture.Width-ProcedureGesture.WrapX-handRightClearance;
            double maxRise=ProcedureGesture.WrapY-verticalClearance;
            // Keep the roll and hand on the surface while the captured pointer can travel farther.
            if (Math.Abs(across)*radius>maxAcross) radius=maxAcross/Math.Abs(across);
            if (rise*radius>maxRise) radius=maxRise/rise;
            return radius;
        }

        internal static double WrapDisplayRadius(ProcedureGesture gesture,double radius)
        {
            if (!UsesLimbSection(gesture)) return radius;
            return radius<=51.7 ? radius*55/51.7 : radius<=ProcedureGesture.WrapRadius ?
                55+(radius-51.7)*(SectionRollRadius-55)/(ProcedureGesture.WrapRadius-51.7) :
                radius+SectionRollRadius-ProcedureGesture.WrapRadius;
        }

        private static byte LimbSectionInk(LimbProfile profile,int x,int y)
        {
            double u=x/(double)profile.Width;
            double v=(y-profile.Slope*u)/(double)profile.Height;
            double contour=u*u+v*v+(u*u-v*v)*u*.14;
            if (contour>1) return 0;
            if (contour>.91) return AnatomyOutline;
            if (contour>.70) return v<.30 ? AnatomyLight : AnatomySkin;

            // Ivory bone sits inside separate masses of muscle. Pair the smaller
            // ends in forearm and calf, and show the row across the palm.
            foreach (var bone in profile.Bones)
            {
                double bx=(x-bone.X)/(double)bone.Width, by=(y-bone.Y)/(double)bone.Height;
                double boundary=bx*bx+by*by+.13*bx*by;
                if (boundary>1) continue;
                if (boundary>.81) return BoneShade;
                if (boundary<.27) return AnatomyLight;
                return SectionBone;
            }

            // Coarse bands of shade separate the muscle groups at native game scale.
            double seam=.19*Math.Cos(u*4)-.08;
            if (Math.Abs(v-seam)<.025 && Math.Abs(u)>.27) return SectionRecess;
            return v>seam || u>.50 ? SectionRecess : SectionTissue;
        }

        private void PrepareLimbSection(BodyPart part)
        {
            bool foot=IsFoot(part);
            byte[] art=foot ? footSectionSprite : null;
            if (sectionPart==part && lastSectionArt==art) return;
            sectionPart=part;
            lastSectionArt=art;
            bool left=IsLeftLimb(part);
            LimbProfile profile=part switch
            {
                BodyPart.RightUpperArm or BodyPart.LeftUpperArm => UpperArmCut,
                BodyPart.RightForearm or BodyPart.LeftForearm => ForearmCut,
                BodyPart.RightHand or BodyPart.LeftHand => PalmCut,
                BodyPart.RightThigh or BodyPart.LeftThigh => ThighCut,
                _ => LowerLegCut
            };
            for (int y=0;y<SectionHeight;y++) for (int x=0;x<SectionWidth;x++)
            {
                int sx=left ? SectionWidth-1-x : x;
                sectionFace[y*SectionWidth+x]=!foot ?
                    LimbSectionInk(profile,sx-SectionWidth/2,y-(SectionY-SectionTop)) :
                    art==null ? SectionPlaceholder(sx,y) : art[y*SpriteHeight/SectionHeight*SpriteWidth+sx*SpriteWidth/SectionWidth];
            }
            // The skin, rather than the roll guide, defines where the cloth sits.
            for (int d=0;d<360;d++)
            {
                int r=0;
                while (r<SectionWidth)
                {
                    int x=SectionX-SectionLeft+Round(r*SectionCos[d]);
                    int y=SectionY-SectionTop+Round(r*SectionSin[d]);
                    if (x<0 || y<0 || x>=SectionWidth || y>=SectionHeight || sectionFace[y*SectionWidth+x]==0) break;
                    r++;
                }
                rim[d]=Math.Max(0,r-1);
            }
            PrepareBandPixels();
        }

        private void PrepareBandPixels()
        {
            // Measure cloth width perpendicular to the actual skin. Filling destination
            // pixels avoids pinholes where neighbouring rays fan out along the instep.
            const int pad=15, width=SectionWidth+2*pad, height=SectionHeight+2*pad;
            int[] distance=new int[width*height];
            for (int i=0;i<distance.Length;i++) distance[i]=int.MaxValue;
            bool skin(int x,int y) => (uint)x<SectionWidth && (uint)y<SectionHeight && sectionFace[y*SectionWidth+x]!=0;
            for (int y=0;y<SectionHeight;y++) for (int x=0;x<SectionWidth;x++)
            {
                if (!skin(x,y) || skin(x-1,y) && skin(x+1,y) && skin(x,y-1) && skin(x,y+1)) continue;
                for (int dy=-pad;dy<=pad;dy++) for (int dx=-pad;dx<=pad;dx++)
                {
                    int pos=(y+pad+dy)*width+x+pad+dx;
                    distance[pos]=Math.Min(distance[pos],dx*dx+dy*dy);
                }
            }
            bandPixels.Clear();
            Array.Fill(bandDepth,sbyte.MinValue);
            for (int y=0;y<height;y++) for (int x=0;x<width;x++)
            {
                int square=distance[y*width+x];
                if (square>pad*pad) continue;
                int depth=Round(Math.Sqrt(square))*(skin(x-pad,y-pad) ? -1 : 1);
                if (depth < -5 || depth>14) continue;
                int px=SectionLeft+x-pad,py=SectionTop+y-pad;
                int angle=(Round(Math.Atan2(py-SectionY,px-SectionX)*180/Math.PI)+360)%360;
                int pixel=py*Width+px;
                bandPixels.Add((pixel,depth,angle));
                bandDepth[pixel]=(sbyte)depth;
            }
        }

        private int DrawLimbSection(ProcedureGesture g)
        {
            bool left=IsLeftLimb(g.Part);
            PrepareLimbSection(g.Part);
            int surfaceY=SectionY-rim[270]+2;
            int dx=g.IsWoundCare ? ProcedureGesture.PadX-SectionX : 0;
            int dy=g.IsWoundCare ? ProcedureGesture.PadY-surfaceY : 0;
            for (int y=0;y<SectionHeight;y++) for (int x=0;x<SectionWidth;x++)
            {
                byte ink=sectionFace[y*SectionWidth+x];
                if (ink!=0) Dot(SectionLeft+x+dx,SectionTop+y+dy,ink);
            }
            // A small dorsal view locates the cut on the foot or the palm.
            byte[] locator=IsFoot(g.Part) ? footSprite : IsHand(g.Part) ? palmSprite : null;
            if (locator!=null)
            {
                const int ox=229,oy=25,w=80,h=40;
                for (int y=0;y<h;y++) for (int x=0;x<w;x++)
                {
                    int sx=x*SpriteWidth/w;
                    var ink=locator[y*SpriteHeight/h*SpriteWidth+(left ? SpriteWidth-1-sx : sx)];
                    if (ink!=0) Dot(ox+x,oy+y,ink);
                }
                int cut=ox+(IsHand(g.Part) ? w/2 : left ? 24 : w-25);
                if (woundSeverity>0)
                {
                    Line(cut-4,oy+15,cut+3,oy+17,DryCut);
                    Line(cut-2,oy+15,cut+2,oy+16,woundMoisture>0 ? Blood : DryCut);
                    if (woundSeverity==2 && woundMoisture>0) Dot(cut+3,oy+17,WetBlood);
                }
                int visibleLayers=g.WrapLayersApplied+(g.PartialTurn!=0 ? 1 : 0);
                for (int layer=0;layer<visibleLayers;layer++)
                {
                    bool partial=layer==g.WrapLayersApplied;
                    var cloth=WrapMaterial(g,partial ? -1 : layer);
                    for (int strip=0;strip<9;strip++) for (int j=0;j<h;j++)
                    {
                        int clothX=cut+(left ? -1 : 1)*(-5+layer*3+strip+j/16-1);
                        int column=(clothX-ox)*SpriteWidth/w;
                        if ((uint)column>=SpriteWidth || locator[j*SpriteHeight/h*SpriteWidth+(left ? SpriteWidth-1-column : column)]==0) continue;
                        if (partial && !g.CurrentWrapCovers(Math.Asin(2.0*j/(h-1)-1))) continue;
                        Dot(clothX,oy+j,strip==0 ? cloth.Edge : strip==8 ? cloth.Light : cloth.Weave(strip,j));
                    }
                }
                Line(cut,oy-3,cut,oy+3,2);
                Line(cut,oy+h-4,cut,oy+h+2,2);
                Line(cut-3,oy-3,cut+3,oy-3,2);
                Line(cut-3,oy+h+2,cut+3,oy+h+2,2);
            }
            return surfaceY+dy;
        }

        private (int x,int y) RimPoint(int degrees,int offset)
        {
            int r=rim[degrees]+offset;
            return (SectionX+Round(r*SectionCos[degrees]), SectionY+Round(r*SectionSin[degrees]));
        }

        private void DrawSectionBand(int layer,BandageCloth cloth,ProcedureGesture partial=null,double freeArc=0,
            BandageJoin? join=null)
        {
            foreach (var point in bandPixels)
            {
                int edge=point.depth-SectionBandDepth(layer);
                if (edge<0 || edge>=SectionClothWidth) continue;
                int d=point.angle;
                if (partial!=null && !SeatedWrapCovers(partial,d*Math.PI/180,freeArc,point.pixel,join)) continue;
                byte ink=edge==0 ? cloth.Edge : edge==SectionClothWidth-1 && LitSectionEdge(d) ? cloth.Light : cloth.Weave(edge,d);
                if (layer==0 && woundSeverity>0 && d>=261 && d<=278 && edge<2) ink=AbsorbedBlood;
                pixels[point.pixel]=ink;
            }
        }

        private static int SectionBandDepth(int layer) => SectionFirstDepth+SectionLayerOverlap*layer;

        private static bool LitSectionEdge(int bearing) => bearing>=193 && bearing<=326;

        private static bool SeatedWrapCovers(ProcedureGesture g,double bearing,double freeArc,
            int pixel=0,BandageJoin? join=null)
        {
            if (!g.CurrentWrapCovers(bearing)) return false;
            if (freeArc<=0 && !join.HasValue) return true;
            double turn=ProcedureGesture.FullTurn;
            double behind=((g.WrapClothAngle-bearing)*g.WrapDirection%turn+turn)%turn;
            if (join.HasValue && Math.Abs(behind-freeArc)<Math.PI/12)
            {
                var seam=join.Value;
                var delta=new Vector2(pixel%Width,pixel/Width)-seam.Center;
                return delta.x*seam.Forward.x+delta.y*seam.Forward.y<=0;
            }
            return behind+1e-8>=freeArc;
        }

        private (int x,int y) SectionBandJoin(int bearing,int layer)
        {
            int middle=SectionBandDepth(layer)+SectionClothWidth/2-1;
            var ideal=RimPoint(bearing,middle);
            var closest=ideal;
            int best=int.MaxValue;
            // Use the physical rim even when the first laid sliver is less than one pixel.
            foreach (var point in bandPixels)
            {
                if (point.depth<middle || point.depth>middle+1) continue;
                int x=point.pixel%Width,y=point.pixel/Width;
                int dx=x-ideal.x,dy=y-ideal.y,distance=dx*dx+dy*dy;
                if (distance>=best) continue;
                closest=(x,y);
                best=distance;
            }
            return closest;
        }

        private double SectionTailAngle(int bearing,int direction,int thickness,double distance)
        {
            double best=double.NegativeInfinity;
            // The supporting ray from the spool runs along the silhouette. Pick it
            // by its angle from the inward ray, so a single stepped rim pixel
            // cannot flip the sign of a tangent estimate.
            for (int step=0;step<=90;step++)
            {
                int at=(bearing-direction*step+360)%360;
                double radius=(rim[(at+357)%360]+2*rim[at]+rim[(at+3)%360])*.25+thickness;
                supportAngles[step]=Math.Atan2(radius*SectionSin[step],distance-radius*SectionCos[step]);
                best=Math.Max(best,supportAngles[step]);
            }
            // Near-collinear pixels on a flat edge are equivalent support points.
            // Blend them so the join does not jump between opposite ends of that edge.
            const double tolerance=.012;
            double weighted=0,weightTotal=0;
            for (int step=0;step<=90;step++)
            {
                double weight=Math.Max(0,1-(best-supportAngles[step])/tolerance);
                weighted+=step*weight;
                weightTotal+=weight;
            }
            return weighted/weightTotal*Math.PI/180;
        }

        private BandageJoin SectionClothSeam(int bearing,int layer,int direction)
        {
            var join=SectionBandJoin(bearing,layer);
            var before=RimPoint((bearing+352)%360,0);
            var after=RimPoint((bearing+8)%360,0);
            var positive=Unit(new Vector2(after.x-before.x,after.y-before.y));
            var normal=new Vector2(positive.y,-positive.x);
            int first=SectionBandDepth(layer);
            float inside=float.PositiveInfinity,outside=float.NegativeInfinity;
            float halfPixel=.5f*(Math.Abs(normal.x)+Math.Abs(normal.y));
            const int reach=SectionClothWidth;
            for (int y=-reach;y<=reach;y++) for (int x=-reach;x<=reach;x++)
            {
                if (Math.Abs(x*positive.x+y*positive.y)>.75f) continue;
                int depth=bandDepth[(join.y+y)*Width+join.x+x]-first;
                if (depth<0 || depth>=SectionClothWidth) continue;
                float at=x*normal.x+y*normal.y;
                inside=Math.Min(inside,at-halfPixel);
                outside=Math.Max(outside,at+halfPixel);
            }
            var origin=new Vector2(join.x,join.y);
            if (outside>inside) origin+=normal*((inside+outside)*.5f);
            var edge=normal*(SectionClothWidth*.5f);
            return new BandageJoin(origin-edge,origin+edge,direction,bearing,LitSectionEdge(bearing));
        }

        private void DrawSectionLeadIn(BandageJoin join,int layer,double laidArc,BandageCloth cloth)
        {
            // Trace the final pixels over the rim with the very same edge that starts the tail.
            int lead=Math.Min(12,Round(laidArc*180/Math.PI));
            if (lead==0) return;
            int pattern=join.PatternAt-lead*join.Direction;
            var edge=SectionClothSeam((pattern+360)%360,layer,join.Direction);
            for (int remaining=lead-4;remaining>0;remaining-=4)
            {
                int next=join.PatternAt-remaining*join.Direction;
                var station=SectionClothSeam((next+360)%360,layer,join.Direction);
                DrawClothPanel(edge.Inner,edge.Outer,station.Outer,station.Inner,cloth,pattern,next,station.LitEdge);
                edge=station;
                pattern=next;
            }
            DrawClothPanel(edge.Inner,edge.Outer,join.Outer,join.Inner,cloth,pattern,join.PatternAt,join.LitEdge);
        }

        private static float Distance(Vector2 v) => (float)Math.Sqrt(v.x*v.x+v.y*v.y);

        private static Vector2 Unit(Vector2 v)
        {
            float length=Distance(v);
            return length>.001f ? v*(1/length) : new Vector2(1,0);
        }

        private BandageJoin DrawSectionWinding(ProcedureGesture g,int rx,int ry,double current,bool fastening)
        {
            for (int i=0;i<g.WrapLayersApplied;i++) DrawSectionBand(i,WrapMaterial(g,i));
            var active=WrapMaterial(g);
            bool winding=current>0 && g.WrapLayersApplied<g.WrapLayersRequired;
            bool showStrip=g.WrapRollLayersRemaining!=0 && (winding || g.Dragging);
            if (!showStrip && !fastening) return default;
            int rollBearing=(Round(g.WrapClothAngle*180/Math.PI)%360+360)%360;
            int layer=winding ? g.WrapLayersApplied : Math.Max(0,g.WrapLayersApplied-1);
            int center=SectionBandDepth(layer)+SectionClothWidth/2-1;
            double distance=g.WrapPullIsLoose ? WrapDisplayRadius(g,ProcedureGesture.TautWrapRadius(g.WrapClothAngle)) :
                WrapDisplayRadius(g);
            double trailing=SectionTailAngle(rollBearing,g.WrapDirection,center,distance);
            double freeArc=winding ? Math.Min(trailing,Math.Abs(g.PartialTurn)) : trailing;
            double contact=g.WrapLayersApplied==0 && !winding ? g.WrapClothAngle :
                g.WrapClothAngle-g.WrapDirection*freeArc;
            int bearing=(Round(contact*180/Math.PI)%360+360)%360;
            double laidArc=winding ? Math.Abs(g.PartialTurn)-freeArc :
                g.WrapLayersApplied>0 ? ProcedureGesture.FullTurn : 0;
            var join=SectionClothSeam(bearing,layer,g.WrapDirection).TurnTowardRoll(rx,ry,laidArc);
            if (winding)
                DrawSectionBand(layer,active,g,freeArc,join);
            if (laidArc>0)
                DrawSectionLeadIn(join,layer,laidArc,winding ? active : WrapMaterial(g,layer));
            if (showStrip && !fastening)
                DrawClothTail(join,rx,ry,active,ClothSag(g));
            return join;
        }
    }
}
