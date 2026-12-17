using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private WardLines _supportLines;

        private void DrawSupportLines()
        {
            bool vent = _session.VentilatorRunning && WardFitted(CriticalGear.Ventilator);
            bool ecmo = _session.EcmoRunning;
            bool pump = _session.BagRemaining(false)>0, blood = _session.BagRemaining(true)>0;
            if (!vent && !ecmo && !pump && !blood) return;

            Vector2 Anchor(BodyPart part) =>
                TryProjectPatientSite(part,out var p) ? p : default;
            var mask = vent ? Anchor(BodyPart.Head) : default;
            var leg = ecmo ? Anchor(BodyPart.LeftThigh) : default;
            var infusion = pump ? Anchor(_session.PumpSite) : default;
            var transfusion = blood ? Anchor(_session.BloodSite) : default;
            (_supportLines ??= new WardLines()).Show(mask,leg,infusion,transfusion,_session.EcmoCirculationSupported);
        }

        // One half-resolution pixel layer behind the bedside controls. Its anchors follow
        // the inpaint pose. Neither a changing selection nor the clock repaints the layer.
        private sealed class WardLines : IDisposable
        {
            private const int Width = 384, Height = 246;
            private static readonly Rect Bounds = new Rect(496,156,Width*2,Height*2);
            private readonly Color32[] pixels = new Color32[Width*Height];
            private readonly Texture2D texture = new Texture2D(Width,Height,TextureFormat.RGBA32,false)
                { wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Point };
            private Vector2 mask, leg, infusion, transfusion;
            private bool arterial, drawn;

            internal void Show(Vector2 head,Vector2 thigh,Vector2 iv,Vector2 blood,bool va)
            {
                if (!drawn || head.x!=mask.x || head.y!=mask.y || thigh.x!=leg.x || thigh.y!=leg.y ||
                    iv.x!=infusion.x || iv.y!=infusion.y || blood.x!=transfusion.x || blood.y!=transfusion.y ||
                    arterial!=va)
                {
                    mask=head; leg=thigh; infusion=iv; transfusion=blood; arterial=va;
                    Array.Clear(pixels,0,pixels.Length);
                    if (mask.x>0) Ventilator();
                    if (leg.x>0) Extracorporeal();
                    if (iv.x>0) Bag(iv,false);
                    if (blood.x>0) Bag(blood,true);
                    texture.SetPixels32(pixels);
                    texture.Apply(false,false);
                    drawn=true;
                }
                GUI.DrawTexture(Bounds,texture,ScaleMode.StretchToFill);
            }

            private static Color32 Pigment(int rgb) =>
                new Color32 { r=(byte)(rgb>>16),g=(byte)(rgb>>8),b=(byte)rgb,a=255 };

            private void Spot(int x,int y,int radius,Color32 color)
            {
                for (int j=-radius;j<=radius;j++)
                    for (int i=-radius;i<=radius;i++)
                    {
                        int u=x+i,v=Height-1-y-j;
                        if ((uint)u<Width && (uint)v<Height && (radius<2 || i*i+j*j<=radius*radius+1))
                            pixels[v*Width+u]=color;
                    }
            }

            private static int X(float x)=>(int)((x-Bounds.x)*.5f);
            private static int Y(float y)=>(int)((y-Bounds.y)*.5f);

            private void Tube(int dye,int glint,bool ribbed,params Vector2[] path)
            {
                // Draw all the casing before its centre so no seam appears across an elbow.
                for (int pass=0;pass<3;pass++)
                {
                    int n=0;
                    Color32 ink=Pigment(pass==0 ? 0x233333 : pass==1 ? dye : glint);
                    for (int p=1;p<path.Length;p++)
                    {
                        int x=X(path[p-1].x),y=Y(path[p-1].y);
                        int dx=X(path[p].x)-x,dy=Y(path[p].y)-y;
                        int steps=Math.Max(Math.Abs(dx),Math.Abs(dy));
                        for (int i=0;i<steps;i++,n++)
                        {
                            if (pass==2 && (ribbed ? n%4!=0 : n%23>13)) continue;
                            int u=x+dx*i/steps,v=y+dy*i/steps;
                            int radius=pass==2 ? 0 : (ribbed ? 3 : 2)-pass;
                            Spot(u,v-(pass==2 && !ribbed ? 1 : 0),radius,ink);
                            if (pass==2 && ribbed) Spot(u,v,1,ink);
                        }
                    }
                }
                Port(path[0],glint);
                Port(path[path.Length-1],glint);
            }

            private void Port(Vector2 p,int glint)
            {
                int x=X(p.x),y=Y(p.y);
                Spot(x,y,3,Pigment(0x253636));
                Spot(x,y,2,Pigment(0xb3b49c));
                Spot(x,y,1,Pigment(glint));
            }

            private void Ventilator()
            {
                // Mask outlet to the inlet below the ventilator screen. Stay between
                // the monitor bezel and the three controls beside the defibrillator.
                Tube(0x59817e,0xb5d9be,true,mask+new Vector2(17,18),
                    new Vector2(675,mask.y+18),new Vector2(694,mask.y+29),
                    new Vector2(728,308),new Vector2(758,330),new Vector2(1020,330),
                    new Vector2(1043,350),new Vector2(1043,411),new Vector2(1058,438),new Vector2(1080,438));
            }

            private void Extracorporeal()
            {
                // Both paths pass below the compressor shelf without entering the footer.
                Tube(0x7f4149,0xc47a78,false,leg+new Vector2(6,-12),new Vector2(688,leg.y+8),
                    new Vector2(726,510),new Vector2(829,536),new Vector2(856,569),
                    new Vector2(868,616),new Vector2(891,638),new Vector2(1058,638),
                    new Vector2(1088,612),new Vector2(1088,591));
                Tube(arterial ? 0xb4483e : 0x855468,arterial ? 0xf28b63 : 0xe5a49f,false,
                    leg+new Vector2(12,-25),new Vector2(700,leg.y-5),new Vector2(737,495),
                    new Vector2(836,521),new Vector2(868,562),new Vector2(880,611),
                    new Vector2(899,626),new Vector2(1050,626),new Vector2(1066,607),
                    new Vector2(1066,563),new Vector2(1076,556));
            }

            private void Bag(Vector2 p,bool blood)
            {
                int tint=blood ? 0x964247 : 0x719392,light=blood ? 0xe48168 : 0xc6e6d8;
                var port=new Vector2(1214,580);
                // Approach the far arm around the foot of the bed, leaving the chest clear.
                if (p.x<624)
                    Tube(tint,light,false,p,new Vector2(545,p.y+18),new Vector2(531,411),
                        new Vector2(531,545),new Vector2(568,586),new Vector2(696,586),
                        new Vector2(732,556),new Vector2(747,490),new Vector2(779,475),
                        new Vector2(1184,475),new Vector2(1200,493),new Vector2(1200,563),port);
                else
                    Tube(tint,light,false,p,new Vector2(704,p.y+6),new Vector2(732,416),
                        new Vector2(748,460),new Vector2(779,475),new Vector2(1184,475),
                        new Vector2(1200,493),new Vector2(1200,563),port);
            }

            public void Dispose() => UnityEngine.Object.Destroy(texture);
        }
    }
}
