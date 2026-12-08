using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class WardNativePatient : IDisposable
    {
        private const int Across = WardPatientRegions.Width*2, Long = WardPatientRegions.Height*2;
        private const int StartingRow = 8, MaxBustEnd = 124;
        private const int LowerJoin = 94, GarmentTaper = 100;
        private const float AcrossPixel = PatientScene.NativePatientWidthScale*2f;
        private const float LongPixel = PatientScene.UprightPatientLengthScale*740f/320f;
        private const int FittedScale = 6;
        private const int FittedAcross = WardPatientRegions.Width*FittedScale, FittedLength = WardPatientRegions.Height*FittedScale;
        internal const float FittedLegacyBreadth = AcrossPixel/LongPixel, FittedBodyBreadth = LongPixel/AcrossPixel;
        internal bool Fitted { get; private set; }
        internal Vector2 Stump { get; private set; }
        private readonly Texture2D texture;
        private readonly Vector2[] anchors = new Vector2[(int)BodyPart.LeftFoot+1];
        internal Sprite Sprite { get; }
        internal WardPatientRegions Regions { get; }

        private WardNativePatient(Color32[] pixels,Color32[] regionMap,int profile)
            : this(pixels,new WardPatientRegions(regionMap,profile,pixels),Long,Across,
                new Vector2(.5f,.5f),2,FilterMode.Point) { }

        private WardNativePatient(Color32[] pixels,WardPatientRegions regions,int length,int across,
            Vector2 pivot,float pixelsPerUnit,FilterMode filter)
        {
            texture = new Texture2D(length,across,TextureFormat.RGBA32,false)
                { filterMode = filter, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(false,true);
            Sprite = Sprite.Create(texture,new Rect(0,0,length,across),pivot,pixelsPerUnit,0,SpriteMeshType.FullRect);
            Regions = regions;
        }

        internal static WardNativePatient Compose(Sprite portrait,Color32[] lowerAtlas,Color32[] regionMap,int profile,LimbLoss loss)
        {
            if (portrait == null || lowerAtlas == null || regionMap == null) return null;
            Color32[] image;
            int width, height;
            try
            {
                if (portrait.packed && portrait.packingRotation != SpritePackingRotation.None) return null;
                Rect rect = portrait.textureRect;
                width = (int)rect.width;
                height = (int)rect.height;
                if (width < 16 || height < 16 || width > 1024 || height > 1024) return null;
                image = ReadPortrait(portrait.texture,rect,width,height);
            }
            catch (UnityException) { return null; }
            catch (ArgumentException) { return null; }

            int left = width, right = -1, bottom = height, top = -1;
            for (int y=0;y<height;y++)
                for (int x=0;x<width;x++)
                {
                    if (image[y*width+x].a < 32) continue;
                    left = Math.Min(left,x); right = Math.Max(right,x);
                    bottom = Math.Min(bottom,y); top = Math.Max(top,y);
                }
            int visibleWidth = right-left+1, visibleHeight = top-bottom+1;
            if (visibleWidth < 12 || visibleHeight < 16) return null;

            // One on-screen zoom factor compensates for the ward's camera and stage scales.
            float zoom = Math.Min(1.10f,Math.Min((Across-4)*AcrossPixel/visibleWidth,
                (MaxBustEnd-StartingRow)*LongPixel/visibleHeight));
            int bodyWidth = Math.Max(1,(int)Math.Round(visibleWidth*zoom/AcrossPixel));
            int bodyHeight = Math.Max(1,(int)Math.Round(visibleHeight*zoom/LongPixel));
            int bustEnd = StartingRow+bodyHeight;
            if (bustEnd < LowerJoin-2) return null;
            int inset = (Across-bodyWidth)/2;
            int frameX = profile%4*Long, frameBottom = (3-profile/4)*Across;
            Color32 LowerPixel(int x,int y) => lowerAtlas[(frameBottom+x)*Long*4+frameX+y];
            BodyPart Site(int x,int y) => (BodyPart)regionMap[((frameBottom+x)/2)*Long*2+(frameX+y)/2].g;
            var combined = new Color32[Across*Long];
            for (int x=inset;x<inset+bodyWidth;x++)
            {
                int sourceX = left+(2*(x-inset)+1)*visibleWidth/(2*bodyWidth);
                for (int y=StartingRow;y<bustEnd;y++)
                {
                    int sourceY = top-(2*(y-StartingRow)+1)*visibleHeight/(2*bodyHeight);
                    Color32 color = image[sourceY*width+sourceX];
                    if (color.a >= 32) combined[x*Long+y] = color;
                }
            }

            var swatches = new List<Color32>();
            Color32 skin = ClothSample(BodyPart.Head,Across/2-bodyWidth/12,Across/2+bodyWidth/12,
                StartingRow+bodyHeight/4,StartingRow+bodyHeight/3,default);
            Color32 coat = ClothSample(BodyPart.Chest,Across/2-12,Across/2+12,88,LowerJoin,default);
            Color32 leftSleeve = ClothSample(BodyPart.LeftForearm,Across/2+20,Across/2+31,91,bustEnd,coat);
            Color32 rightSleeve = ClothSample(BodyPart.RightForearm,Across/2-30,Across/2-19,91,bustEnd,coat);
            Color32 shirt = ClothSample(BodyPart.Abdomen,Across/2-9,Across/2+9,100,bustEnd,coat);
            int coatShade = Luma(LowerPixel(Across/2,116));
            int sleeveShade = Luma(LowerPixel(Across/2+25,103));
            int trouserShade = Luma(LowerPixel(Across/2-11,196));
            int join = Math.Min(LowerJoin,bustEnd);
            for (int x=0;x<Across;x++)
                for (int y=join;y<Long;y++)
                {
                    int index = x*Long+y;
                    Color32 portraitPixel = combined[index];
                    Color32 color = LowerPixel(x,y);
                    if (color.a == 0)
                    {
                        // Let the shoulder edge approach the new silhouette a few pixels at a time.
                        // At the elbow the baked alpha owns the separation between the belly and arms.
                        int expansion = Math.Max(0,(GarmentTaper-y+1)/2);
                        bool touchesGarment = expansion != 0 &&
                            (LowerPixel(Math.Max(0,x-expansion),y).a != 0 || LowerPixel(Math.Min(Across-1,x+expansion),y).a != 0);
                        if (!touchesGarment) combined[index] = default;
                        continue;
                    }

                    BodyPart site = Site(x,y);
                    Color32 cloth;
                    int reference;
                    bool boot = site == BodyPart.LeftFoot || site == BodyPart.RightFoot;
                    bool trouser = site == BodyPart.LeftThigh || site == BodyPart.RightThigh ||
                        site == BodyPart.LeftLowerLeg || site == BodyPart.RightLowerLeg;
                    switch (site)
                    {
                        case BodyPart.RightHand:
                        case BodyPart.LeftHand: cloth = skin; reference = 128; break;
                        case BodyPart.RightUpperArm:
                        case BodyPart.RightForearm: cloth = rightSleeve; reference = sleeveShade; break;
                        case BodyPart.LeftUpperArm:
                        case BodyPart.LeftForearm: cloth = leftSleeve; reference = sleeveShade; break;
                        case BodyPart.Chest:
                        case BodyPart.Abdomen: cloth = shirt; reference = coatShade; break;
                        default: cloth = shirt; reference = trouserShade; break;
                    }
                    // The bandaged right stump has its own wrap color. Never extend the original
                    // portrait's sleeve or shade over it once the short generated sleeve ends.
                    bool stump = (loss == LimbLoss.RightForearm && site == BodyPart.RightForearm && y >= 100) ||
                        (loss == LimbLoss.LeftLowerLeg && site == BodyPart.LeftLowerLeg && y >= 182);
                    if (cloth.a != 0 && !stump && !boot)
                    {
                        Color32 tinted = MatchShade(color,cloth,reference);
                        color = trouser ? Blend(color,tinted,50) : tinted;
                    }
                    // Keep the native embroidery, folds and vest panels down to the cut of the portrait.
                    // Only the final eight rows blend into the separately painted shirt and sleeves.
                    int originalInk = Math.Max(0,Math.Min(100,(bustEnd-y)*100/8));
                    combined[index] = portraitPixel.a >= 32 && originalInk > 0 && !stump ?
                        Blend(color,portraitPixel,originalInk) : color;
                }
            return new WardNativePatient(combined,regionMap,profile);

            Color32 ClothSample(BodyPart site,int xMin,int xMax,int yMin,int yMax,Color32 fallback)
            {
                swatches.Clear();
                for (int x=xMin;x<xMax;x++)
                    for (int y=yMin;y<yMax;y++)
                    {
                        Color32 ink = combined[x*Long+y];
                        if (ink.a >= 32 && Site(x,y) == site) swatches.Add(ink);
                    }
                if (swatches.Count == 0) return fallback;
                swatches.Sort((a,b) => Luma(a).CompareTo(Luma(b)));
                return swatches[(swatches.Count-1)*2/3];
            }
        }

        private static int Luma(Color32 color) => (color.r*30+color.g*59+color.b*11)/100;

        private static Color32 MatchShade(Color32 original,Color32 cloth,int reference)
        {
            int shift = (Luma(original)-reference)*3/4;
            int light = Luma(cloth);
            byte Tone(byte channel) => (byte)Math.Max(14,Math.Min(245,(channel*4+light)/5+shift));
            return new Color32(Tone(cloth.r),Tone(cloth.g),Tone(cloth.b),original.a);
        }

        internal bool TryAnchor(BodyPart part,Vector2 ideal,out Vector2 anchor)
        {
            int index = (int)part;
            if (anchors[index] == Vector2.zero)
                anchors[index] = Regions.TryCenter(part,ideal,out var center) ? center : new Vector2(-1,-1);
            anchor = anchors[index];
            return anchor.x >= 0;
        }

        private static Color32 Blend(Color32 original,Color32 source,int amount) => new Color32(
            (byte)((original.r*(100-amount)+source.r*amount)/100),
            (byte)((original.g*(100-amount)+source.g*amount)/100),
            (byte)((original.b*(100-amount)+source.b*amount)/100),original.a);

        private static Color32[] ReadPortrait(Texture2D original,Rect crop,int width,int height)
        {
            if (original.isReadable)
            {
                Color[] colors = original.GetPixels((int)crop.x,(int)crop.y,width,height);
                return Array.ConvertAll(colors,color=>(Color32)color);
            }

            RenderTexture previous = RenderTexture.active;
            RenderTexture buffer = RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32);
            var accessible = new Texture2D(width,height,TextureFormat.RGBA32,false);
            try
            {
                buffer.filterMode = FilterMode.Point;
                Graphics.Blit(original,buffer,new Vector2(crop.width/original.width,crop.height/original.height),
                    new Vector2(crop.x/original.width,crop.y/original.height));
                RenderTexture.active = buffer;
                accessible.ReadPixels(new Rect(0,0,width,height),0,0,false);
                return accessible.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(buffer);
                Object.Destroy(accessible);
            }
        }

        public void Dispose()
        {
            Regions.Dispose();
            if (Sprite != null) Object.Destroy(Sprite);
            if (texture != null) Object.Destroy(texture);
        }
    }
}
