using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class WardNativePatient
    {
        internal const int PatternWidth = 180, PatternHeight = 352, PatternCount = 5;

        internal static Color32[] LoadTailoring()
        {
            // Numerical IDs must bypass the importer's colour conversion and compression.
            return TryReadDataPng("Textures/doctor_ward_tailoring.png",PatternWidth*PatternCount,
                PatternHeight,PatternHeight,out var data,out _) ? data : null;
        }

        // Only these original garment patterns ship with the mod. The counter supplies
        // the bust, silhouette and palette at the moment the visitor lies down.
        internal static WardNativePatient ComposeTailored(string key,Sprite portrait,Color32[] patterns,LimbLoss loss)
        {
            if (portrait == null || patterns == null || patterns.Length != PatternWidth*PatternHeight*PatternCount)
                return null;
            try
            {
                if (portrait.packed && portrait.packingRotation != SpritePackingRotation.None) return null;
                Rect rect = portrait.textureRect;
                int w = (int)rect.width, h = (int)rect.height;
                if (w<16 || h<16 || w>1024 || h>1024) return null;
                return Tailor(ReadPortrait(portrait.texture,rect,w,h),w,h,patterns,PatternFor(key),loss);
            }
            catch (UnityException) { return null; }
            catch (ArgumentException) { return null; }
        }

        private static int PatternFor(string key)
        {
            string name = (key ?? "").ToLowerInvariant();
            if (name.Contains("sec") || name.Contains("officer") || name.Contains("merc")) return 1;
            if (name.Contains("upper") || name.Contains("corpo") || name == "landlord") return 2;
            if (name.Contains("med") || name.Contains("chef") || name.Contains("farmer")) return 4;
            if (name.Contains("scav") || name.Contains("eng") || name.Contains("miner") ||
                name.Contains("rev") || name == "courrier") return 0;
            return 3;
        }

        private static WardNativePatient Tailor(Color32[] source,int width,int height,Color32[] patterns,int style,LimbLoss loss)
        {
            Color32 Source(int x,int y) => source[(height-1-y)*width+x];
            int left=width,right=-1,top=height,bottom=-1;
            for (int y=0;y<height;y++)
                for (int x=0;x<width;x++)
                    if (Source(x,y).a>=32)
                    {
                        left=Math.Min(left,x); right=Math.Max(right,x);
                        top=Math.Min(top,y); bottom=Math.Max(bottom,y);
                    }
            int upper=bottom-top+1;
            if (right-left<12 || upper<16) return null;
            int seamLeft=width,seamRight=-1;
            for (int y=bottom-Math.Min(3,upper/8);y<=bottom;y++)
                for (int x=left;x<=right;x++)
                    if (Source(x,y).a>=32) { seamLeft=Math.Min(seamLeft,x); seamRight=Math.Max(seamRight,x); }
            float span=seamRight-seamLeft+1;
            if (span<12) return null;
            // Counter sprites often finish with a dark horizontal ink stroke at the
            // counter edge. End the garment join above that stroke, at native scale.
            int joinRows=Math.Max(2,Math.Min(10,upper/18));
            float center=(seamLeft+seamRight+1)*.5f, unitX=span/169f, unitY=upper/178f;
            // Estimate the collar from the sustained widening into the shoulders.
            // A broad hat or helmet must not push the neck into the top of the face.
            int shoulder=(int)(upper*.54f),wide=0;
            for (int y=(int)(upper*.34f);y<(int)(upper*.70f);y++)
            {
                int rowLeft=width,rowRight=-1;
                for (int x=left;x<=right;x++)
                    if (Source(x,top+y).a>=32) { rowLeft=Math.Min(rowLeft,x); rowRight=Math.Max(rowRight,x); }
                wide=rowRight-rowLeft>=span*.70f ? wide+1 : 0;
                if (wide>=4) { shoulder=y-3; break; }
            }
            float neck=Math.Max(upper*.38f,Math.Min(upper*.56f,shoulder*.95f));
            Color32 skin = Sample(.37f,.63f,.19f,.43f,new Color32(167,119,91,255),true);
            Color32 outer=Sample(.21f,.39f,.78f,.99f,new Color32(91,92,87,255));
            Color32 shirt=Sample(.45f,.55f,.77f,.99f,outer);
            Color32 leftSleeve=Sample(.03f,.17f,.83f,.99f,outer);
            Color32 rightSleeve=Sample(.83f,.97f,.83f,.99f,outer);
            if (style==2) outer=Blend(leftSleeve,rightSleeve,50);
            Color32 trouser=Blend(style==2 ? new Color32(62,61,67,255) : new Color32(59,69,72,255),outer,26);
            var boot=Blend(new Color32(50,45,43,255),trouser,24);
            var trim=Blend(outer,new Color32(144,136,109,255),52);
            var leather=Blend(new Color32(47,47,52,255),outer,28);
            var metal=new Color32(151,142,120,255);
            int w=right-left+1,h=upper+(int)Math.Ceiling(PatternHeight*unitY);
            byte[] parts=new byte[w*h];
            var pixels=new Color32[w*h];
            for (int x=0;x<w;x++)
            {
                int sourceX=x+left;
                float lateral=(sourceX+.5f-center)/span*2;
                int px=(int)Math.Floor(PatternWidth*.5f+(sourceX+.5f-center)/unitX);
                // The shirt opening between long lapels needs a longer taper than a cuff.
                int taper=joinRows+(style==2 ? (int)(upper*.13f*Math.Max(0,1-Math.Abs(lateral)*1.7f)) : 0);
                Color32 edge=default;
                for (int y=bottom-taper;y>=bottom-taper-3 && y>=top;y--)
                    if (Source(sourceX,y).a>=32) { edge=Source(sourceX,y); break; }
                var stripe=Sample(Math.Max(0,(sourceX-seamLeft)/span-.018f),
                    Math.Min(.99f,(sourceX-seamLeft)/span+.018f),style==2 ? .70f : .76f,style==2 ? .87f : .91f,edge);
                for (int y=0;y<h;y++)
                {
                    int index=x*h+y;
                    if (y<upper)
                    {
                        Color32 original=Source(sourceX,top+y);
                        if (original.a==0) continue;
                        bool arm=y>=neck && Math.Abs(lateral)>.40f+.25f*Math.Min(1,(y-neck)/(upper*.22f));
                        parts[index]=(byte)(y<neck ? BodyPart.Head : arm ?
                            (lateral<0 ? BodyPart.RightUpperArm : BodyPart.LeftUpperArm) :
                            y<upper*.95f ? BodyPart.Chest : BodyPart.Abdomen);
                        if (y>=upper-taper && edge.a>=32)
                        {
                            // Fade out the counter-edge ink without cutting into the original face or shoulders.
                            var continued=Blend(edge,stripe,25);
                            original=Blend(original,continued,Math.Min(100,(y-upper+taper+1)*120/taper));
                        }
                        pixels[index]=original;
                        continue;
                    }
                    int py=(int)((y-upper)/unitY);
                    if (px<0 || px>=PatternWidth || py>=PatternHeight) continue;
                    var pattern=patterns[(PatternHeight-1-py)*PatternWidth*PatternCount+style*PatternWidth+px];
                    if (pattern.a==0) continue;
                    var site=(BodyPart)pattern.r;
                    // Cuts follow a shallow arc, so a bandage sits on the end of the surviving limb.
                    int armCut=39-(int)(Math.Abs(px-21)*.30f), legCut=241-(int)(Math.Abs(px-110)*.36f);
                    bool armLoss=loss==LimbLoss.RightForearm && (site==BodyPart.RightForearm || site==BodyPart.RightHand);
                    bool legLoss=loss==LimbLoss.LeftLowerLeg && (site==BodyPart.LeftLowerLeg || site==BodyPart.LeftFoot);
                    int cut=armLoss ? armCut : legCut;
                    if ((armLoss || legLoss) && py>cut) continue;
                    bool sleeve=site==BodyPart.RightForearm || site==BodyPart.LeftForearm;
                    Color32 cloth=pattern.g switch {
                        1 => sleeve ? (lateral<0 ? leftSleeve : rightSleeve) : outer,
                        2 => shirt, 3 => trouser, 4 => boot, 5 => skin, 6 => metal, 7 => trim, _ => leather
                    };
                    if (style==1 && sleeve && pattern.g==5)
                        cloth=lateral<0 ? leftSleeve : rightSleeve;
                    if (!sleeve && pattern.g==1 && stripe.a>=32)
                    {
                        int carry=style==2 ? 80 : Math.Max(0,45-py/2);
                        cloth=Blend(cloth,stripe,carry);
                    }
                    if (style==2 && pattern.g==2 && stripe.a>=32) cloth=Blend(cloth,stripe,60);
                    int shade=pattern.b+(px<90 ? 2 : -2);
                    if (pattern.g==3) shade=128+(shade-128)*3/4;
                    Color32 color=Fabric(cloth,shade);
                    int runout=style==2 ? 32 : 18;
                    if (py<runout && edge.a>=32)
                        color=Blend(color,Blend(edge,stripe,25),(runout-py)*100/runout);
                    if ((armLoss || legLoss) && py>=cut-4)
                        color=Fabric(new Color32(132,77,67,255),py>=cut-1 ? 95 : 144);
                    pixels[index]=color; parts[index]=(byte)site;
                }
            }
            // Project the single native-resolution surface into the ward's separate
            // length and breadth scales, exactly like any other fitted patient.
            float middle=w*.5f;
            float fit=Math.Min(120f/h,38f/(w*FittedBodyBreadth));
            var owners=new byte[FittedLength*FittedAcross];
            Vector2 stump=Vector2.zero;
            int stumpCount=0;
            var sums=new Vector2[(int)BodyPart.LeftFoot+1];
            var counts=new int[sums.Length];
            for (int row=0;row<FittedLength;row++)
            {
                float along=(row+.5f)/FittedScale;
                int y=Mathf.FloorToInt((along-4)/fit);
                if (y<0 || y>=h) continue;
                for (int col=0;col<FittedAcross;col++)
                {
                    float across=(col+.5f)/FittedScale;
                    int x=Mathf.FloorToInt(middle+(across-20)/(fit*FittedBodyBreadth));
                    if (x<0 || x>=w || pixels[x*h+y].a<32) continue;
                    byte site=parts[x*h+y];
                    owners[row*FittedAcross+col]=site;
                    Vector2 atlas=new Vector2(along,40-across);
                    sums[site]+=atlas; counts[site]++;
                    float py=(y-upper)/unitY;
                    if ((loss==LimbLoss.RightForearm && site==(byte)BodyPart.RightForearm && py>=32) ||
                        (loss==LimbLoss.LeftLowerLeg && site==(byte)BodyPart.LeftLowerLeg && py>=234))
                    { stump+=atlas; stumpCount++; }
                }
            }
            var regions=new WardPatientRegions(owners,FittedScale);
            FillFilterBorder(pixels,h,w);
            var result=new WardNativePatient(pixels,regions,h,w,new Vector2(60f/(fit*h),middle/w),1f/fit,FilterMode.Bilinear)
                { Fitted=true };
            for (int i=1;i<counts.Length;i++)
                result.anchors[i]=counts[i]>0 && regions.TryCenter((BodyPart)i,sums[i]/counts[i],out var anchor) ?
                    anchor : new Vector2(-1,-1);
            if (stumpCount>0)
            {
                var site=loss==LimbLoss.RightForearm ? BodyPart.RightForearm : BodyPart.LeftLowerLeg;
                regions.TryCenter(site,stump/stumpCount,out var tip);
                result.Stump=tip-new Vector2(16,20);
            }
            return result;

            Color32 Sample(float x1,float x2,float y1,float y2,Color32 fallback,bool warm=false)
            {
                var colors=new List<Color32>();
                for (int y=top+(int)(upper*y1);y<=top+(int)(upper*y2);y+=2)
                    for (int x=seamLeft+(int)(span*x1);x<=seamLeft+(int)(span*x2);x+=2)
                    {
                        Color32 ink=Source(x,y);
                        if (ink.a>=32 && (!warm || ink.r>ink.g+6 && ink.g>=ink.b+2)) colors.Add(ink);
                    }
                if (colors.Count==0) return fallback;
                colors.Sort((a,b)=>Luma(a).CompareTo(Luma(b)));
                return colors[colors.Count*3/5];
            }
        }

        private static Color32 Fabric(Color32 color,int tone)
        {
            byte Shade(byte value) => (byte)Math.Max(9,Math.Min(247,value+(tone-128)*(value+74)/173));
            return new Color32(Shade(color.r),Shade(color.g),Shade(color.b),255);
        }
    }
}
