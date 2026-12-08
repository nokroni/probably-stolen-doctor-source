using UnityEngine;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorNightDesk
    {
        private const string RoomSpriteKey = "doctor_night_desk_room";
        private const float RoomPixelsPerUnit = 200f;

        internal static void FitStageSprite(LoadedMod mod)
        {
            DoctorTradeFurniture.Bind(mod);
            if (!mod.PaperSprites.TryGetValue(RoomSpriteKey, out var room) || room == null ||
                room.pixelsPerUnit == RoomPixelsPerUnit)
                return;

            // The native night map uses world-space sprites. Preserve the original 9.6-by-5.4 footprint.
            room.texture.filterMode = FilterMode.Point;
            var sprite = Sprite.Create(room.texture, room.rect, new Vector2(.5f, .5f), RoomPixelsPerUnit,
                0, SpriteMeshType.FullRect);
            sprite.name = room.name;
            mod.PaperSprites[RoomSpriteKey] = sprite;
            Object.Destroy(room);
        }
    }
}
