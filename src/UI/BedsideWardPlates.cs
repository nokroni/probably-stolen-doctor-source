using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private Texture2D _wardEnamel;
        private static readonly Color ClockEnamel = new Color(.89f,1f,.90f,1f);

        private bool DrawWardPlate(Rect plate, Color? tint = null)
        {
            if (!InteractiveWard) return false;
            if (_wardEnamel == null)
            {
                foreach (var mod in ModLoader.Mods)
                {
                    if (mod.Manifest?.ID != DoctorMod.ModId || mod.Textures == null) continue;
                    if (mod.Textures.TryGetValue("doctor_ward_enamel",out _wardEnamel) && _wardEnamel != null)
                        _wardEnamel.filterMode = FilterMode.Point;
                    break;
                }
            }
            if (_wardEnamel == null) return false;
            if (Event.current.type != EventType.Repaint) return true;

            // The enamel has an eight-pixel frame. Keep the bevel at the same
            // scale on the timer, the long thought box, and small labels.
            const float imageBorder = 8;
            float border = Mathf.Min(imageBorder,Mathf.FloorToInt(Mathf.Min(plate.width,plate.height)*.22f));
            float cutX = imageBorder/_wardEnamel.width, cutY = imageBorder/_wardEnamel.height;
            Color previous = GUI.color;
            if (tint.HasValue) GUI.color = tint.Value;
            for (int row = 0; row < 3; row++)
            {
                float y = row == 0 ? plate.y : row == 1 ? plate.y+border : plate.yMax-border;
                float height = row == 1 ? plate.height-2*border : border;
                float v = row == 0 ? 1-cutY : row == 1 ? cutY : 0;
                for (int column = 0; column < 3; column++)
                {
                    float x = column == 0 ? plate.x : column == 1 ? plate.x+border : plate.xMax-border;
                    float width = column == 1 ? plate.width-2*border : border;
                    float u = column == 0 ? 0 : column == 1 ? cutX : 1-cutX;
                    GUI.DrawTextureWithTexCoords(new Rect(x,y,width,height),_wardEnamel,
                        new Rect(u,v,column == 1 ? 1-2*cutX : cutX,row == 1 ? 1-2*cutY : cutY));
                }
            }
            GUI.color = previous;
            return true;
        }
    }
}
