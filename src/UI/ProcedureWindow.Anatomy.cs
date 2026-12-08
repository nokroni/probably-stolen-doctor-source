using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;

namespace ProbablyStolenDoctor.UI
{
    internal sealed partial class ProcedureWindow
    {
        private const int SpriteWidth=144, SpriteHeight=72;
        private const byte AnatomyOutline=24, AnatomySkin=25, AnatomyLight=26, AnatomyHighlight=27;
        private const byte SectionRecess=28, SectionTissue=29, SectionBone=30;
        private byte[] palmSprite, footSprite, footSectionSprite;

        private static bool IsHand(BodyPart part) => part is BodyPart.RightHand or BodyPart.LeftHand;
        private static bool IsFoot(BodyPart part) => part is BodyPart.RightFoot or BodyPart.LeftFoot;

        // The retail loader registers Textures asynchronously. Read the tiny palette sprite
        // once, then invalidate the panel even if the player's pointer has been stationary.
        private void BindAnatomy(BodyPart part)
        {
            if (IsHand(part)) LoadAnatomy(ref palmSprite,"doctor_procedure_palm");
            if (IsFoot(part))
            {
                LoadAnatomy(ref footSprite,"doctor_procedure_foot");
                LoadAnatomy(ref footSectionSprite,"doctor_procedure_foot_section",section:true);
            }
        }

        private void LoadAnatomy(ref byte[] sprite,string key,bool section=false)
        {
            if (sprite!=null) return;
            foreach (var mod in ModLoader.Mods)
            {
                if (mod.Manifest?.ID!=DoctorMod.ModId || mod.Textures==null) continue;
                if (!mod.Textures.TryGetValue(key,out var texture) || texture==null ||
                    texture.width!=SpriteWidth || texture.height!=SpriteHeight) return;
                var source=texture.GetPixels32();
                if (source==null || source.Length!=SpriteWidth*SpriteHeight) return;
                var inks=new byte[source.Length];
                for (int y=0;y<SpriteHeight;y++) for (int x=0;x<SpriteWidth;x++)
                {
                    var c=source[(SpriteHeight-1-y)*SpriteWidth+x];
                    if (c.a<128) continue;
                    inks[y*SpriteWidth+x]=section ?
                        (c.r<106 ? AnatomyOutline : c.r<160 ? SectionRecess : c.r<195 ? SectionTissue :
                            c.r<216 ? AnatomyLight : SectionBone) :
                        (c.r<106 ? AnatomyOutline : c.r<162 ? SkinShade :
                            c.r<199 ? AnatomySkin : c.r<221 ? AnatomyLight : AnatomyHighlight);
                }
                sprite=inks;
                imageValid=false;
                return;
            }
        }

        private bool DrawAnatomy(BodyPart part,int cx,int cy,bool radiograph,bool debris=false)
        {
            var sprite=IsHand(part) ? palmSprite : IsFoot(part) ? footSprite : null;
            if (sprite==null) return false;
            bool left=part is BodyPart.LeftHand or BodyPart.LeftFoot;
            int width=debris ? 218 : 308, height=width/2;
            // Center a dressing on the palm or midfoot. Move the palm toward the left
            // for the three-chip task so its original targets and the tray stay clear.
            int startX=debris ? 0 : cx-width/2;
            int startY=debris ? 36 : cy-(IsHand(part) ? height*43/100 : height/2);
            for (int x=0;x<Width;x++) { upperEdge[x]=Height; lowerEdge[x]=-1; }
            for (int y=Math.Max(7,startY);y<Math.Min(Height-7,startY+height);y++)
            {
                int row=(y-startY)*SpriteHeight/height*SpriteWidth;
                for (int x=Math.Max(7,startX);x<Math.Min(Width-7,startX+width);x++)
                {
                    int sx=(x-startX)*SpriteWidth/width;
                    byte ink=sprite[row+(left ? SpriteWidth-1-sx : sx)];
                    if (ink==0)
                    {
                        if (y<=cy) { upperEdge[x]=Height; lowerEdge[x]=-1; }
                        continue;
                    }
                    pixels[y*Width+x]=radiograph ? (ink==AnatomyOutline ? Seam : Radiograph) : ink;
                    // Wrap the section that contains the wound. Gauze must not bridge
                    // the air gap between a thumb and the palm.
                    if (y<=cy || lowerEdge[x]==y-1)
                    {
                        upperEdge[x]=Math.Min(y,upperEdge[x]);
                        lowerEdge[x]=y;
                    }
                }
            }
            return true;
        }
    }
}
