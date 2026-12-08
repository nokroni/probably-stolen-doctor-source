using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProbablyStolenDoctor.UI
{
    // The map uses the same pixels as the painted patient, rotated head-up.
    internal sealed class WardPatientRegions : IDisposable
    {
        internal const int Width = 40, Height = 128;
        private const int AtlasWidth = Height*4, AtlasHeight = Width*4;
        private readonly int scale, rasterWidth, rasterHeight;
        private readonly byte[] owners;
        private readonly (int index,byte part,byte adjacent,float distance)[] contour;
        private readonly Vector2 headMark;
        private readonly Color32[] raster;
        private readonly Color32[] inks = new Color32[(int)BodyPart.LeftFoot+1];
        private readonly int[] strokes = new int[(int)BodyPart.LeftFoot+1];
        private Vector2[] chestPads;
        private Texture2D texture;
        private bool dirty = true;
        private float lastWidth = -1, lastHeight = -1;

        internal WardPatientRegions(Color32[] atlas,int frame,Color32[] composite = null)
            : this(LegacyOwners(atlas,frame,composite),2) { }

        private static byte[] LegacyOwners(Color32[] atlas,int frame,Color32[] composite)
        {
            const int w = Width*2, h = Height*2;
            var map = new byte[w*h];
            int across = frame%4*Height, bottom = AtlasHeight-(frame/4+1)*Width;
            for (int y=0;y<h;y++)
                for (int x=0;x<w;x++)
                {
                    Color32 pixel = atlas[(bottom+x/2)*AtlasWidth+across+y/2];
                    byte part = composite == null ? pixel.r : pixel.g;
                    byte alpha = composite == null ? pixel.a : composite[x*h+y].a;
                    if (alpha != 0 && part <= (byte)BodyPart.LeftFoot) map[y*w+x] = part;
                }
            return map;
        }

        internal WardPatientRegions(byte[] map,int samplesPerUnit)
        {
            scale = samplesPerUnit;
            rasterWidth = Width*scale; rasterHeight = Height*scale;
            if (map.Length != rasterWidth*rasterHeight) throw new ArgumentException("Invalid ward region dimensions.");
            owners = map;
            raster = new Color32[map.Length];
            contour = BuildContour();
            headMark = FindHeadMark();
        }

        private (int,byte,byte,float)[] BuildContour()
        {
            var adjacent = new byte[owners.Length];
            var distanceSquared = new int[owners.Length];
            // Distances are in half-texels, to the finite segment between two unlike cells.
            // Cache only the narrow contour band; all hit tests still use the untouched ownership map.
            int radius = Math.Max(2,scale);
            for (int y=0;y<rasterHeight;y++)
                for (int x=0;x<rasterWidth;x++)
                {
                    byte part = Owner(x,y);
                    byte right = Owner(x+1,y), below = Owner(x,y+1);
                    if (part != right) Stamp(x+1,y,true,part,right);
                    if (part != below) Stamp(x,y+1,false,part,below);
                    if (x == 0 && part != 0) Stamp(x,y,true,0,part);
                    if (y == 0 && part != 0) Stamp(x,y,false,0,part);
                }
            var band = new List<(int,byte,byte,float)>();
            for (int y=0;y<rasterHeight;y++)
                for (int x=0;x<rasterWidth;x++)
                {
                    int source = y*rasterWidth+x;
                    if (distanceSquared[source] == 0) continue;
                    band.Add(((rasterHeight-1-y)*rasterWidth+x,owners[source],adjacent[source],
                        (float)Math.Sqrt(distanceSquared[source])*.5f));
                }
            return band.ToArray();

            void Stamp(int bx,int by,bool vertical,byte before,byte after)
            {
                for (int normal=-radius;normal<radius;normal++)
                {
                    byte part = normal<0 ? before : after;
                    if (part == 0) continue;
                    byte other = normal<0 ? after : before;
                    int normalDistance = normal*2+1;
                    for (int along=1-radius;along<radius;along++)
                    {
                        int x = bx+(vertical ? normal : along), y = by+(vertical ? along : normal);
                        if (Owner(x,y) != part) continue;
                        int tangent = Math.Max(0,Math.Abs(along)*2-1);
                        int squared = normalDistance*normalDistance+tangent*tangent;
                        int index = y*rasterWidth+x;
                        int previous = distanceSquared[index];
                        if (previous != 0 && (squared>previous || squared==previous && other>=adjacent[index])) continue;
                        distanceSquared[index] = squared; adjacent[index] = other;
                    }
                }
            }
        }

        private byte Owner(int x,int y) =>
            x >= 0 && x < rasterWidth && y >= 0 && y < rasterHeight ? owners[y*rasterWidth+x] : (byte)0;

        internal BodyPart Hit(Rect bounds,Vector2 pointer)
        {
            if (!bounds.Contains(pointer)) return BodyPart.None;
            int x = (int)((pointer.x-bounds.x)*rasterWidth/bounds.width);
            int y = (int)((pointer.y-bounds.y)*rasterHeight/bounds.height);
            return (BodyPart)Owner(x,y);
        }

        private Vector2 FindHeadMark()
        {
            int top = rasterHeight, bottom = -1;
            for (int i=0;i<owners.Length;i++)
                if (owners[i] == (byte)BodyPart.Head)
                {
                    int y = i/rasterWidth;
                    top = Math.Min(top,y); bottom = Math.Max(bottom,y);
                }
            if (bottom < top) return new Vector2(-1,-1);
            // Use the middle of the crown/hat. A dot on the geometric head centre obscures the eyes.
            for (int y=top+(bottom-top)/5;y<=bottom;y++)
            {
                int start=0, width=0, bestWidth=0, center=0;
                for (int x=0;x<rasterWidth;x++)
                {
                    if (Owner(x,y) != (byte)BodyPart.Head) { width=0; continue; }
                    if (width == 0) start=x;
                    if (++width > bestWidth) { bestWidth=width; center=start+width/2; }
                }
                if (bestWidth>0) return new Vector2((center+.5f)/rasterWidth,(y+.5f)/rasterHeight);
            }
            return new Vector2(-1,-1);
        }

        internal Vector2 HeadMarker(Rect bounds,Vector2 fallback) => headMark.x<0 ? fallback :
            new Vector2(bounds.x+bounds.width*headMark.x,bounds.y+bounds.height*headMark.y);

        internal bool TryCenter(BodyPart site,Vector2 atlasAnchor,out Vector2 anchor)
        {
            int x = (int)((Width-atlasAnchor.y)*scale), y = (int)(atlasAnchor.x*scale);
            anchor = atlasAnchor;
            if (Owner(x,y) == (byte)site) return true;
            int best = Int32.MaxValue;
            for (int row=0;row<rasterHeight;row++)
                for (int column=0;column<rasterWidth;column++)
                {
                    if (Owner(column,row) != (byte)site) continue;
                    int distance = (column-x)*(column-x)+(row-y)*(row-y);
                    if (distance >= best) continue;
                    best = distance;
                    anchor = new Vector2((row+.5f)/scale,Width-(column+.5f)/scale);
                }
            return best != Int32.MaxValue;
        }

        internal bool TryChestPad(int number,out Vector2 atlas)
        {
            chestPads ??= FindChestPads();
            atlas = default;
            if (chestPads.Length == 0) return false;
            atlas = chestPads[number == 1 ? 0 : 1];
            return true;
        }

        private Vector2[] FindChestPads()
        {
            int left = rasterWidth, right = -1, top = rasterHeight, bottom = -1;
            for (int row=0;row<rasterHeight;row++)
                for (int column=0;column<rasterWidth;column++)
                {
                    if (Owner(column,row) != (byte)BodyPart.Chest) continue;
                    left = Math.Min(left,column); right = Math.Max(right,column);
                    top = Math.Min(top,row); bottom = Math.Max(bottom,row);
                }
            if (left >= right || top >= bottom) return Array.Empty<Vector2>();
            // The atlas runs head to foot, then from the patient's left to right.
            float head = (top+.5f)/scale, foot = (bottom+.5f)/scale;
            float patientLeft = Width-(right+.5f)/scale, patientRight = Width-(left+.5f)/scale;
            Vector2 At(float along,float across) =>
                new Vector2(head+(foot-head)*along,patientLeft+(patientRight-patientLeft)*across);
            TryCenter(BodyPart.Chest,At(.30f,.75f),out var upper);
            TryCenter(BodyPart.Chest,At(.76f,.23f),out var lower);
            return upper.x < lower.x && upper.y > lower.y ? new[] { upper,lower } : Array.Empty<Vector2>();
        }

        internal void Style(BodyPart site,Color color,int stroke)
        {
            int index = (int)site;
            Color32 ink = color;
            if (ink.Equals(inks[index]) && stroke == strokes[index]) return;
            inks[index] = ink;
            strokes[index] = stroke;
            dirty = true;
        }

        internal void Draw(Rect bounds)
        {
            if (bounds.width<=0 || bounds.height<=0) return;
            if (texture == null)
            {
                texture = new Texture2D(rasterWidth,rasterHeight,TextureFormat.RGBA32,false)
                    { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            }
            if (dirty || bounds.width != lastWidth || bounds.height != lastHeight)
            {
                // Shared seams receive one line. Greater clinical urgency claims it; ties have one stable owner.
                float pixelsPerUnit = (rasterWidth/bounds.width+rasterHeight/bounds.height)*.5f;
                foreach (var (index,part,adjacent,distance) in contour)
                {
                    int rank=strokes[part], other=strokes[adjacent];
                    Color32 ink=inks[part];
                    float width = rank >= 4 ? 1.45f : rank == 3 ? 1.24f : 1f;
                    float coverage = Math.Min(1f,Math.Max(0f,width*pixelsPerUnit+.5f-distance));
                    if (rank == 0 || other>rank || (rank==other && adjacent!=0 && part>adjacent)) coverage=0;
                    ink.a=(byte)(ink.a*coverage+.5f);
                    raster[index]=ink;
                }
                texture.SetPixels32(raster);
                texture.Apply(false,false);
                dirty = false;
                lastWidth=bounds.width; lastHeight=bounds.height;
            }
            GUI.DrawTexture(bounds,texture,ScaleMode.StretchToFill,true);
        }

        public void Dispose()
        {
            if (texture != null) Object.Destroy(texture);
            texture = null;
        }
    }
}
