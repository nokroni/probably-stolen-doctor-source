using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class ProcedureWindow
    {
        private const float TuckSettleTime = .192f, SeatedClaspHold = .180f;
        private const int SectionClothWidth=8, LongitudinalClothWidth=31, LongitudinalRollWidth=13;
        private float _lastWrapLayerAt = float.NegativeInfinity;
        private float _claspReleasedAt, _claspSeatsAt, _claspVisibleUntil;
        private ClinicSession _fasteningSession;
        private ProcedureGesture _fasteningGesture;

        private void BeginFastening(ClinicSession session,ProcedureGesture gesture)
        {
            _fasteningSession = session;
            _fasteningGesture = gesture;
            _claspReleasedAt = Time.unscaledTime;
            _claspSeatsAt = Math.Max(_claspReleasedAt,_lastWrapLayerAt+TuckSettleTime);
            _claspVisibleUntil = 0;
        }

        internal ProcedureGesture DisplayedProcedure(ClinicSession session) => session?.ActiveProcedure ??
            (session == _fasteningSession && Time.unscaledTime < _claspVisibleUntil ? _fasteningGesture : null);

        internal void ClearFastening()
        {
            _lastWrapLayerAt = float.NegativeInfinity;
            _fasteningSession = null;
            _fasteningGesture = null;
            _claspVisibleUntil = 0;
        }

        private (int x,int y) DrawWrapClasp(ProcedureGesture g,int rx,int ry,BandageJoin join,double progress,
            bool behindLimb=false,int rollWidth=0)
        {
            // The tab starts against the side of the roll and draws inward to the laid cloth.
            rx -= Round(18*g.WrapDirection*Math.Sin(g.WrapAngle));
            ry += Round(18*g.WrapDirection*Math.Cos(g.WrapAngle));
            var contact=join.Center;
            int x = Round(rx+(contact.x-rx)*progress), y = Round(ry+(contact.y-ry)*progress);
            var material = WrapMaterial(g,g.WrapLayersApplied-1);
            DrawClothTail(join,x,y,material,0,behindLimb,rollWidth);
            SolidRect(x-8,y-4,17,9,GripShade);
            SolidRect(x-7,y-3,15,7,Steel);
            Line(x-6,y-2,x+6,y-2,GloveLight);
            Dot(x-5,y+1,GripShade);
            Dot(x+5,y+1,GripShade);
            return (x,y);
        }

        private readonly struct BandageCloth
        {
            internal readonly byte Edge, Face, Light;
            private readonly int marking;
            internal BandageCloth(byte edge,byte face,byte light,int marking)
            { Edge=edge; Face=face; Light=light; this.marking=marking; }

            // A solid welt or paired ticks identify the two medicated rolls at small sizes.
            internal byte Weave(int across,int along)
            {
                if (marking==1 && across==3) return Light;
                if (marking==2 && (across==3 || across==5) && ((along/3)&1)==0) return Light;
                if (marking==3 && (across+Math.Abs(along/3%2)*2)%5==0 && along%3==0) return Light;
                return Face;
            }
        }

        private static BandageCloth BandageFor(DressingKind kind) => kind switch
        {
            DressingKind.Hemostatic => new BandageCloth(37,38,39,1),
            DressingKind.Topical => new BandageCloth(40,41,42,2),
            _ => new BandageCloth(36,43,44,0)
        };

        private static readonly BandageCloth GraftCloth = new BandageCloth(45,46,47,3);
        private static BandageCloth WrapMaterial(ProcedureGesture gesture,int layer=-1) =>
            gesture.Treatment==PartTreatment.Graft ? GraftCloth :
            BandageFor(layer<0 ? gesture.Dressing : gesture.WrapLayerKind(layer));

        internal static void DrawBandageSwatch(Rect row,DressingKind kind)
        {
            if (Event.current.type!=EventType.Repaint) return;
            var cloth=BandageFor(kind);
            var swatch=new Rect(row.x+8,row.yMax-7,25,5);
            void Paint(Rect rect,byte index)
            {
                var c=WorkColors[index];
                Box(rect,new Color(c.r/255f,c.g/255f,c.b/255f,1));
            }
            Paint(swatch,cloth.Edge);
            Paint(new Rect(swatch.x+1,swatch.y+1,23,3),cloth.Face);
            Paint(new Rect(swatch.x+1,swatch.y,23,1),cloth.Light);
            for(int i=0;i<8;i++)
                Paint(new Rect(swatch.x+3+i,swatch.y+1,1,3),cloth.Weave(i,0));
        }

        private readonly Texture2D[,] siteDressings=new Texture2D[(int)BodyPart.LeftFoot+1,12];
        private readonly int[,] siteDressingMaterials=new int[(int)BodyPart.LeftFoot+1,12];

        private static double ClothContactAngle(ProcedureGesture gesture,double trailingArc=.48)
        {
            double seatedArc=gesture.WrapLayersApplied>0 ? trailingArc : Math.Min(trailingArc,Math.Abs(gesture.PartialTurn));
            return gesture.WrapClothAngle-gesture.WrapDirection*seatedArc;
        }

        private static double ClothSag(ProcedureGesture gesture) => gesture.WrapReady || gesture.WrapNeedsEasing ? 0 :
            15*gesture.WrapSlack*gesture.WrapDirection;

        private void DrawWrapTrack(ProcedureGesture gesture)
        {
            for (int bearing=0;bearing<360;bearing+=30)
            {
                for (int step=0;step<=7;step++)
                {
                    double angle=(bearing+step)*Math.PI/180;
                    double radius=WrapDisplayRadius(gesture,ProcedureGesture.TautWrapRadius(angle));
                    double dx=Math.Cos(angle),dy=Math.Sin(angle);
                    Dot(Round(ProcedureGesture.WrapX+dx*radius),Round(ProcedureGesture.WrapY+dy*radius),Steel);
                    Dot(Round(ProcedureGesture.WrapX+dx*(radius+1)),Round(ProcedureGesture.WrapY+dy*(radius+1)),Steel);
                }
            }
        }

        private void DrawWrapPullGuide(ProcedureGesture gesture)
        {
            if (gesture.WrapReady || !gesture.WrapPullIsLoose) return;
            double angle=gesture.WrapAngle;
            double dx=Math.Cos(angle),dy=Math.Sin(angle);
            double radius=WrapDisplayRadius(gesture,gesture.WrapPullTarget);
            // Two chevrons show which way to move the roll without covering the grip.
            int direction=gesture.WrapNeedsEasing ? -1 : 1;
            for (int side=-1;side<=1;side+=2)
            {
                double centerX=ProcedureGesture.WrapX-side*dy*16,centerY=ProcedureGesture.WrapY+side*dx*16;
                int tipX=Round(centerX+dx*(radius+7+3*direction)),tipY=Round(centerY+dy*(radius+7+3*direction));
                double baseX=centerX+dx*(radius+7-3*direction),baseY=centerY+dy*(radius+7-3*direction);
                Line(Round(baseX-4*dy),Round(baseY+4*dx),tipX,tipY,GloveLight);
                Line(Round(baseX+4*dy),Round(baseY-4*dx),tipX,tipY,GloveLight);
            }
        }

        private readonly struct BandageJoin
        {
            internal readonly Vector2 Inner, Outer, Forward;
            internal readonly int PatternAt, Direction;
            internal readonly bool LitEdge;
            internal Vector2 Center => (Inner+Outer)*.5f;

            internal BandageJoin(Vector2 inner,Vector2 outer,int direction,int patternAt,bool litEdge)
            {
                Inner=inner; Outer=outer; Direction=direction; PatternAt=patternAt; LitEdge=litEdge;
                var cross=outer-inner;
                Forward=Unit(new Vector2(-cross.y,cross.x))*direction;
            }

            internal BandageJoin TurnTowardRoll(int x,int y,double laidArc)
            {
                float turn=(float)Math.Clamp(1-laidArc/.12,0,1);
                if (turn==0) return this;
                var center=Center;
                var towards=Unit(new Vector2(x,y)-center);
                var forward=Unit(Forward*(1-turn)+towards*turn);
                var edge=new Vector2(forward.y,-forward.x)*(Direction*Distance(Outer-Inner)*.5f);
                return new BandageJoin(center-edge,center+edge,Direction,PatternAt,LitEdge);
            }
        }

        private void DrawClothTail(BandageJoin join,int rx,int ry,BandageCloth cloth,double sag,
            bool behindLimb=false,int rollWidth=0)
        {
            var from=join.Center;
            var roll=new Vector2(rx,ry);
            var towards=roll-from;
            float length=Distance(towards);
            float halfWidth=Distance(join.Outer-join.Inner)*.5f;
            if (length<1 || halfWidth==0) return;
            int pattern=join.PatternAt,direction=join.Direction;
            Vector2 inner=join.Inner,outer=join.Outer;
            var heading=towards*(1/length);
            float alignment=heading.x*join.Forward.x+heading.y*join.Forward.y;
            // Keep a short or reversing pull from curling back through the starting edge.
            float bend=Math.Clamp((alignment+.45f)/.65f,0,1);
            var launch=Unit(heading*(1-bend)+join.Forward*bend);
            var p1=from+launch*Math.Min(14,length*.36f);
            var p2=roll-towards*.28f;
            var bow=new Vector2(-heading.y,heading.x)*Math.Clamp((float)sag,-length*.25f,length*.25f);
            var normal=(join.Outer-join.Inner)*(1/(2*halfWidth));
            int lanes=rollWidth==0 ? SectionClothWidth : LongitudinalClothWidth;
            int segments=Math.Max(4,(int)Math.Ceiling(length/3));
            for (int i=1;i<=segments;i++)
            {
                float t=i/(float)segments,s=1-t;
                var point=from*(s*s*s)+p1*(3*s*s*t)+p2*(3*s*t*t)+roll*(t*t*t)+bow*(16*s*s*t*t);
                var forward=(p1-from)*(3*s*s)+(p2-p1)*(6*s*t)+(roll-p2)*(3*t*t)+bow*(32*s*t*(s-t));
                // The cloth narrows only where the roll covers it.
                float taper=Math.Clamp(1-(1-t)*length/12,0,1);
                float width=rollWidth==0 ? halfWidth : halfWidth+(rollWidth*.5f-halfWidth)*taper*taper;
                var target=Unit(new Vector2(forward.y,-forward.x))*direction;
                if (target.x*normal.x+target.y*normal.y>=0) normal=target;
                var outward=normal*width;
                DrawClothPanel(inner,outer,point+outward,point-outward,cloth,
                    pattern+Round(length*(i-1)/segments)*direction,pattern+Round(length*i/segments)*direction,
                    join.LitEdge,behindLimb,lanes);
                inner=point-outward;
                outer=point+outward;
            }
        }

        private void DrawClothPanel(Vector2 a,Vector2 b,Vector2 c,Vector2 d,BandageCloth cloth,int start,int end,
            bool lit,bool behindLimb=false,int lanes=SectionClothWidth)
        {
            // Each panel shares the previous panel's edge, so there is no separate end cap.
            int left=(int)Math.Floor(Math.Min(Math.Min(a.x,b.x),Math.Min(c.x,d.x)));
            int right=(int)Math.Ceiling(Math.Max(Math.Max(a.x,b.x),Math.Max(c.x,d.x)));
            int top=(int)Math.Floor(Math.Min(Math.Min(a.y,b.y),Math.Min(c.y,d.y)));
            int bottom=(int)Math.Ceiling(Math.Max(Math.Max(a.y,b.y),Math.Max(c.y,d.y)));
            float Cross(Vector2 u,Vector2 v) => u.x*v.y-u.y*v.x;
            bool Inside(Vector2 p,Vector2 u,Vector2 v,Vector2 w,out float across,out float along)
            {
                float area=Cross(v-u,w-u);
                across=along=0;
                if (Math.Abs(area)<.001f) return false;
                across=Cross(p-u,w-u)/area;
                along=Cross(v-u,p-u)/area;
                return across>=-.001f && along>=-.001f && across+along<=1.001f;
            }
            for (int y=top;y<=bottom;y++) for (int x=left;x<=right;x++)
            {
                if (behindLimb && (uint)x<Width && y>=upperEdge[x] && y<=lowerEdge[x]) continue;
                var p=new Vector2(x,y);
                float across,along;
                if (Inside(p,a,b,c,out float u,out float v)) { across=u+v; along=v; }
                else if (Inside(p,a,c,d,out u,out v)) { across=u; along=u+v; }
                else continue;
                int lane=Math.Clamp((int)(across*lanes),0,lanes-1);
                int weave=Round(start+(end-start)*along);
                byte ink=lanes==LongitudinalClothWidth ? LongitudinalClothInk(cloth,lane,weave) :
                    lane==0 ? cloth.Edge : lane==lanes-1 && lit ? cloth.Light : cloth.Weave(lane,weave);
                Dot(x,y,ink);
            }
        }

        internal void DrawSiteDressing(Vector2 point,float size,double angle,ClinicSession session,BodyPart site)
        {
            bool graft=session.GraftInPlace(site);
            int layers=graft ? 3 : session.DressingLayersApplied(site);
            if (layers<=0) return;
            int bearing=(Round(angle*12/Math.PI)%12+12)%12;
            int materials=graft ? -1 : 1;
            if (!graft)
                for (int i=0;i<layers;i++) materials=(materials<<2)|(int)session.DressingLayerKind(site,i);
            var texture=siteDressings[(int)site,bearing];
            if (texture==null || siteDressingMaterials[(int)site,bearing]!=materials)
            {
                const int side=36;
                var pixels=new Color32[side*side];
                double alongX=Math.Cos(bearing*Math.PI/12),alongY=Math.Sin(bearing*Math.PI/12);
                // The first turn has a full fabric width. Later shingled turns leave a
                // distinct exposed strip of each earlier material along the limb.
                int width=9+(layers-1)*4;
                for (int y=0;y<side;y++) for (int x=0;x<side;x++)
                {
                    double dx=x-17.5,dy=y-17.5,across=-dx*alongY+dy*alongX;
                    double along=dx*alongX+dy*alongY+.20*across+.8*Math.Cos(across/8);
                    int lane=(int)Math.Floor(along+width*.5);
                    if (Math.Abs(across)>13 || lane<0 || lane>=width) continue;
                    int layer=Math.Min(layers-1,lane/4), local=lane-layer*4;
                    var cloth=graft ? GraftCloth : BandageFor(session.DressingLayerKind(site,layer));
                    byte ink=Math.Abs(across)>11 || local==0 ? cloth.Edge :
                        local==1 || (lane+x)%13==0 ? cloth.Light : cloth.Weave(local,(int)across+16);
                    pixels[(side-1-y)*side+x]=WorkColors[ink];
                }
                if (texture==null)
                {
                    texture=new Texture2D(side,side,TextureFormat.RGBA32,false);
                    texture.filterMode=FilterMode.Point;
                    texture.wrapMode=TextureWrapMode.Clamp;
                    siteDressings[(int)site,bearing]=texture;
                }
                texture.SetPixels32(pixels); texture.Apply(false,false);
                siteDressingMaterials[(int)site,bearing]=materials;
            }
            Color saved=GUI.color;
            GUI.color=Paper;
            GUI.DrawTexture(new Rect(point.x-size/2,point.y-size/2,size,size),texture);
            GUI.color=saved;
        }
    }
}
