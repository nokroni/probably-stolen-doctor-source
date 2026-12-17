using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class WardNativePatient
    {
        // Practice charts don't carry a store visitor. Keep the same patient for
        // the life of a chart without consuming an encounter or gameplay RNG roll.
        internal static string PracticePose(int seed,bool femaleOnly)
        {
            uint hash = unchecked((uint)seed * 2654435761u);
            hash ^= hash >> 16;
            bool female = femaleOnly || (hash & 1u) == 0;
            uint pick = (hash >> 1) % (female ? 41u : 33u);
            if (female)
                return pick < 14 ? "femaleLower"+(pick+1) :
                    pick < 28 ? "femaleScav"+(pick-13) : "femaleUpper"+(pick-27);
            return pick < 11 ? "maleLower"+(pick+1) :
                pick < 24 ? "maleScav"+(pick-10) : "maleUpper"+(pick-23);
        }

        internal static WardNativePatient RefinedVisitor(string visitor,int seed,bool femaleOnly,LimbLoss loss,out string pose)
        {
            pose = visitor == "doctor_silva_bed" ? "doctor_silva" : visitor;
            if (!string.IsNullOrEmpty(pose))
            {
                var exact = ComposeRefined(pose,loss);
                if (exact != null) return exact;
            }
            // Aliases and visitors added by another mod can lack a matching pose.
            // Named patients always take priority over the anonymous practice pool.
            pose = PracticePose(seed,femaleOnly || (visitor?.StartsWith("female",StringComparison.Ordinal) ?? false));
            return ComposeRefined(pose,loss);
        }

        internal static WardNativePatient ComposeRefined(string key,LimbLoss loss)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (char c in key)
                if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')) return null;

            try
            {
                const int width = 288;
                if (!TryReadDataPng($"WardPatients/doctor_ward_pose_{key}.png",width,256,1024,out var pose,out int height) ||
                    !TryReadDataPng($"WardPatients/doctor_ward_pose_sites_{key}.png",width,256,1024,out var sites,out int siteHeight) ||
                    height != siteHeight) return null;
                return RenderSelected(null,pose,sites,width,height,loss);
            }
            catch (UnityException) { return null; }
            catch (ArgumentException) { return null; }
        }

        internal static WardNativePatient ComposeSilva(Sprite portrait,LimbLoss loss)
        {
            if (portrait == null) return null;
            try
            {
                if (!TryReadSilvaLayer("patch",out var patch,out int h) ||
                    !TryReadSilvaLayer("sites",out var sites,out int siteHeight) || h!=siteHeight) return null;
                const int w = 288;
                var source = RegisteredPortrait(portrait,w);
                if (source == null) return null;
                return RenderSelected(source,patch,sites,w,h,loss);
            }
            catch (UnityException) { return null; }
            catch (ArgumentException) { return null; }
        }

        private static bool TryReadSilvaLayer(string layer,out Color32[] pixels,out int height)
        {
            string path = "WardPatients/doctor_ward_"+layer+"_doctor_silva.png";
            return TryReadDataPng(path,288,256,1024,out pixels,out height);
        }

        private static bool TryReadDataPng(string path,int width,int minHeight,int maxHeight,out Color32[] pixels,out int height)
        {
            pixels = null; height = 0;
            if (!ModHelper.ModFileExists(DoctorMod.ModId,path)) return false;
            byte[] bytes = ModHelper.ReadModFileBytes(DoctorMod.ModId,path);
            if (bytes == null || bytes.Length == 0) return false;
            var texture = new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            try
            {
                if (!ImageConversion.LoadImage(texture,bytes) || texture.width!=width ||
                    texture.height<minHeight || texture.height>maxHeight) return false;
                height=texture.height;
                pixels=texture.GetPixels32();
                return true;
            }
            finally { UnityEngine.Object.Destroy(texture); }
        }

        // These counter portraits occupy full, untrimmed 288x211 frames. Convert
        // the Unity bottom-up raster to the source artist's top-down coordinates.
        private static Color32[] RegisteredPortrait(Sprite sprite,int expectedWidth)
        {
            if (sprite.packed && sprite.packingRotation != SpritePackingRotation.None) return null;
            var rect = sprite.textureRect;
            int width = (int)rect.width, height = (int)rect.height;
            if (width != expectedWidth || height != 211 || sprite.textureRectOffset != Vector2.zero) return null;
            var packed = ReadPortrait(sprite.texture,rect,width,height);
            var original = new Color32[packed.Length];
            for (int y=0;y<height;y++)
                Array.Copy(packed,(height-1-y)*width,original,y*width,width);
            return original;
        }

        private static WardNativePatient RenderSelected(Color32[] original,Color32[] patch,Color32[] sites,
            int width,int height,LimbLoss loss)
        {
            int left=width, right=-1, crown=height, heel=-1;
            // Keep the exact authored color samples. The pose uses differing along/across
            // scales, so fit the native raster with a pivot and axis scale, not a resized copy.
            var pixels = new Color32[width*height];
            var owners = new byte[FittedLength*FittedAcross];
            int count = (int)BodyPart.LeftFoot+1;
            var sums = new Vector2[count];
            var counts = new int[count];
            Vector2 stumpSum = Vector2.zero;
            int stumpCount = 0;
            byte cut = loss == LimbLoss.RightForearm ? (byte)1 : loss == LimbLoss.LeftLowerLeg ? (byte)2 : (byte)0;
            for (int y=0;y<height;y++)
                for (int x=0;x<width;x++)
                {
                    int src = (height-1-y)*width+x;
                    Color32 site = sites[src];
                    if (site.a != 255 || site.r == 0 || site.r >= count) return null;
                    Color32 color = patch[src];
                    if (original != null)
                    {
                        if (color.a == 0 && y < original.Length/width)
                            color = original[y*width+x];
                        // Silva's painted layer can override opacity only at the portrait join.
                        if ((site.g & 16) != 0) color.a = site.b;
                    }
                    else if ((site.g & 240) != 0 || site.b != 0)
                        return null;
                    if (color.a >= 32)
                    {
                        left=Math.Min(left,x); right=Math.Max(right,x); crown=Math.Min(crown,y); heel=Math.Max(heel,y);
                    }
                    if (color.a == 0 || cut != 0 && (site.g & 3) == cut) continue;
                    if (cut != 0 && ((site.g >> 2) & 3) == cut)
                        color = new Color32(133,76,67,color.a);
                    pixels[x*height+y] = color;
                }
            if (heel<=crown || right<=left) return null;
            const float aspect = FittedBodyBreadth;
            float scale = Math.Min(120f/(heel-crown+1),38f/((right-left+1)*aspect));
            float middle = (left+right+1)*.5f;
            for (int row=0;row<FittedLength;row++)
            {
                float along = (row+.5f)/FittedScale;
                int y = Mathf.FloorToInt(crown+(along-4)/scale);
                if (y<0 || y>=height) continue;
                for (int col=0;col<FittedAcross;col++)
                {
                    float across = (col+.5f)/FittedScale;
                    int x = Mathf.FloorToInt(middle+(across-20)/(scale*aspect));
                    if (x<0 || x>=width) continue;
                    int src = (height-1-y)*width+x;
                    Color32 site = sites[src];
                    if (pixels[x*height+y].a < 32) continue;
                    Vector2 atlas = new Vector2(along,40-across);
                    if (cut != 0 && ((site.g >> 2) & 3) == cut)
                    {
                        stumpSum += atlas; stumpCount++;
                    }
                    owners[row*FittedAcross+col] = site.r;
                    sums[site.r] += atlas; counts[site.r]++;
                }
            }
            if (counts[(int)BodyPart.Chest] == 0 || counts[(int)BodyPart.Head] == 0) return null;
            var regions = new WardPatientRegions(owners,FittedScale);
            // Body origin is the center of the 128x40 logical frame. Its fourth unit
            // is the crown. Preserve these coordinates for every other bedside layer.
            var pivot = new Vector2((crown+60f/scale)/height,middle/width);
            FillFilterBorder(pixels,height,width);
            var result = new WardNativePatient(pixels,regions,height,width,pivot,1f/scale,FilterMode.Bilinear)
                { Fitted = true };
            Vector2 origin = new Vector2(16,20);
            for (int i=1;i<count;i++)
            {
                if (counts[i]>0 && regions.TryCenter((BodyPart)i,sums[i]/counts[i],out var center)) result.anchors[i]=center;
                else result.anchors[i]=new Vector2(-1,-1);
            }
            if (cut != 0)
            {
                int part = (int)(cut == 1 ? BodyPart.RightForearm : BodyPart.LeftLowerLeg);
                Vector2 tip = stumpCount>0 ? stumpSum/stumpCount : result.anchors[part];
                if (regions.TryCenter((BodyPart)part,tip,out var visibleTip)) tip = visibleTip;
                result.Stump = tip-origin;
            }
            return result;
        }

        // Unity samples straight-alpha colors. Give transparent edge pixels their
        // neighbor's ink to prevent bilinear filtering a black halo into the silhouette.
        private static void FillFilterBorder(Color32[] pixels,int width,int height)
        {
            for (int y=1;y<height-1;y++)
                for (int x=1;x<width-1;x++)
                {
                    int p = y*width+x;
                    if (pixels[p].a != 0) continue;
                    Color32 neighbor = pixels[p-1];
                    if (pixels[p+1].a > neighbor.a) neighbor = pixels[p+1];
                    if (pixels[p-width].a > neighbor.a) neighbor = pixels[p-width];
                    if (pixels[p+width].a > neighbor.a) neighbor = pixels[p+width];
                    if (neighbor.a == 0) continue;
                    neighbor.a = 0;
                    pixels[p] = neighbor;
                }
        }
    }
}
