using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    // Front view. Canvas coordinates and clinical side names use opposite left/right conventions.
    internal sealed class AnatomyMap : IDisposable
    {
        internal const int Width = 192, Height = 188;

        private sealed class Segment
        {
            public readonly BodyPart Part;
            public readonly int X, Y;
            public readonly int[] Outline;
            private readonly bool mirrored;

            public Segment(BodyPart part, int x, int y, params int[] outline)
            {
                Part = part;
                X = x;
                Y = y;
                Outline = outline;
            }

            public Segment Mirror(BodyPart part)
            {
                return new Segment(part, this);
            }

            private Segment(BodyPart part, Segment source) : this(part, Width - 1 - source.X, source.Y, source.Outline)
            {
                mirrored = true;
            }

            public double SampleX(int x)
            {
                // Sample one silhouette from both sides. Opposite half-open polygon edges
                // otherwise disagree at the exact center of a few edge pixels.
                if (Part == BodyPart.Head || Part == BodyPart.Chest || Part == BodyPart.Abdomen)
                    x = Math.Min(x, Width - 1 - x);
                else if (mirrored) x = Width - 1 - x;
                return x + .5;
            }
        }

        private static readonly Segment[] Figure = CreateFigure();
        private static readonly BodyPart[] Ownership = RasterizeFigure();
        private static readonly BodyPart[] ArmLossOwnership = ClipLimb(Ownership,LimbLoss.RightForearm);
        private static readonly BodyPart[] LegLossOwnership = ClipLimb(Ownership,LimbLoss.LeftLowerLeg);
        private static readonly byte[] Master = DrawMaster(Ownership);
        private static readonly byte[] ArmLossMaster = DrawMaster(ArmLossOwnership);
        private static readonly byte[] LegLossMaster = DrawMaster(LegLossOwnership);
        private static readonly Color32 Black = new Color(0f, 0f, 0f, 1f);
        private static readonly Color32 White = new Color(1f, 1f, 1f, 1f);

        // A broken bone, a drop, a dressing with crossed tape, and two rails with straps.
        private static readonly string[] Break = {
            ".....##.##.", "....#######", "....##...##", ".....##.##.", "......###..", ".....###...", ".....#.....",
            "...#.......", "..###......", "..###......", ".##.##.....", "##...##....", "#######....", ".##.##....." };
        private static readonly string[] CompactBreak = {
            "....##.##", "....#####", ".....###.", ".....##..", "...#.....", "..##.....", ".###.....", "#####....", "##.##...." };
        private static readonly string[] Drop = { "...#...", "..###..", "..###..", ".#####.", ".#.###.", "##.####", "#######", ".#####.", "..###.." };
        private static readonly string[] Ripples = { ".##...##.", "#..###..#", ".........", ".##...##.", "#..###..#" };
        private static readonly string[] Flame = { "...#...", "...##..", ".#.##..", ".#####.", "###.##.", "##..###", ".#..##.", "..###.." };
        private static readonly string[] Dressing = { "...##..", "..####.", ".##..##", "##.#.##", "##..##.", ".####..", "..##..." };
        private static readonly string[] Splint = { ".#...#.", ".#...#.", "#######", ".#...#.", ".#...#.", "#######", ".#...#.", ".#...#." };
        // A joint head sits above an open cup; after reduction it rests inside the cup.
        private static readonly string[] Displaced = {
            ".......##...", "......####..", "......####..", ".......##...", "............",
            "..#....#....", "..#....#....", "..##..##....", "...####.....", "....##......" };
        private static readonly string[] Reduced = {
            "............", "....##......", "...####.....", "..#.##.#....", "..#....#....",
            "..##..##....", "...####.....", "....##......" };

        private readonly byte[] raster = new byte[Width * Height];
        private readonly Color32[] upload = new Color32[Width * Height];
        private readonly PartInjury[] marks = new PartInjury[Figure.Length];
        private BodyPart previousSelection;
        private BodyPart previousExamFocus;
        private LimbLoss previousLoss;
        private Texture2D texture;

        private static Segment[] CreateFigure()
        {
            var head = new Segment(BodyPart.Head, 95, 19,
                89,5, 103,5, 108,8, 111,13, 111,24, 109,29, 104,33, 100,35,
                92,35, 88,33, 83,29, 81,24, 81,13, 84,8);
            var chest = new Segment(BodyPart.Chest, 95, 53,
                86,37, 106,37, 114,39, 118,43, 119,49, 118,55, 114,62, 110,67,
                104,70, 88,70, 82,67, 78,62, 74,55, 73,49, 74,43, 78,39);
            var abdomen = new Segment(BodyPart.Abdomen, 95, 85,
                87,72, 105,72, 110,75, 113,83, 114,89, 112,95, 108,98, 102,100,
                96,101, 90,100, 84,98, 80,95, 78,89, 79,83, 82,75);
            var upperArm = new Segment(BodyPart.RightUpperArm, 59, 46,
                50,41, 59,39, 66,37, 72,39, 72,49, 68,53, 62,54, 56,52, 49,51, 47,48, 47,44);
            var forearm = new Segment(BodyPart.RightForearm, 34, 46,
                25,41, 33,39, 40,39, 44,41, 46,44, 46,48, 43,51, 39,53, 31,53, 25,52, 22,49, 22,44);
            var hand = new Segment(BodyPart.RightHand, 11, 47,
                5,39, 12,39, 15,36, 17,36, 18,40, 21,43, 21,50, 19,54, 15,56,
                7,56, 3,54, 1,50, 1,43, 2,41);
            var thigh = new Segment(BodyPart.RightThigh, 83, 117,
                78,97, 84,99, 91,101, 95,104, 94,115, 91,126, 89,133,
                86,136, 78,136, 74,133, 73,123, 74,110, 75,101);
            var lowerLeg = new Segment(BodyPart.RightLowerLeg, 81, 153,
                76,137, 87,137, 90,141, 89,149, 86,157, 84,169, 82,172,
                77,172, 75,169, 74,160, 72,152, 72,145);
            var foot = new Segment(BodyPart.RightFoot, 78, 178,
                75,173, 83,173, 85,176, 85,182, 83,184, 69,184, 67,182, 67,180, 70,177, 73,176);

            return new[] { head, chest, abdomen,
                upperArm, upperArm.Mirror(BodyPart.LeftUpperArm), forearm, forearm.Mirror(BodyPart.LeftForearm),
                hand, hand.Mirror(BodyPart.LeftHand), thigh, thigh.Mirror(BodyPart.LeftThigh),
                lowerLeg, lowerLeg.Mirror(BodyPart.LeftLowerLeg), foot, foot.Mirror(BodyPart.LeftFoot) };
        }

        private static BodyPart[] RasterizeFigure()
        {
            var map = new BodyPart[Width * Height];
            foreach (Segment part in Figure)
            {
                int[] shape = part.Outline;
                for (int y = 0; y < Height; y++)
                    for (int x = 0; x < Width; x++)
                    {
                        double px = part.SampleX(x), py = y + .5;
                        bool inside = false;
                        for (int i = 0, j = shape.Length - 2; i < shape.Length; j = i, i += 2)
                        {
                            int ax = shape[i], ay = shape[i + 1], bx = shape[j], by = shape[j + 1];
                            if ((ay > py) != (by > py) && px < ax + (py - ay) * (bx - ax) / (by - ay))
                                inside = !inside;
                        }
                        if (!inside) continue;
                        int index = y * Width + x;
                        if (map[index] != BodyPart.None) throw new InvalidOperationException("Overlapping anatomy map segments.");
                        map[index] = part.Part;
                    }
            }
            return map;
        }

        private static BodyPart[] ClipLimb(BodyPart[] intact, LimbLoss loss)
        {
            var map = (BodyPart[])intact.Clone();
            for (int i = 0; i < map.Length; i++)
            {
                var part = map[i];
                if (loss == LimbLoss.RightForearm &&
                    (part == BodyPart.RightHand || part == BodyPart.RightForearm && i%Width < 33) ||
                    loss == LimbLoss.LeftLowerLeg &&
                    (part == BodyPart.LeftFoot || part == BodyPart.LeftLowerLeg && i/Width > 153))
                    map[i] = BodyPart.None;
            }
            return map;
        }

        private static BodyPart[] PublicShape(LimbLoss loss) =>
            loss == LimbLoss.RightForearm ? ArmLossOwnership : loss == LimbLoss.LeftLowerLeg ? LegLossOwnership : Ownership;

        private static byte[] DrawMaster(BodyPart[] map)
        {
            var pixels = new byte[Width * Height];
            for (int i = Width; i < pixels.Length - Width; i++)
            {
                BodyPart part = map[i];
                if (part == BodyPart.None) continue;
                // Thicken inward so the black joint gaps remain clickable as background.
                for (int offsetY = -1; offsetY <= 1; offsetY++)
                    for (int offsetX = -1; offsetX <= 1; offsetX++)
                        if (map[i + offsetY * Width + offsetX] != part) pixels[i] = 1;
                if (map[i-2] != part || map[i+2] != part ||
                    map[i-2*Width] != part || map[i+2*Width] != part) pixels[i] = 1;
            }
            // Patient-side marks live in the surrounding black field and have no hit target.
            Orientation(pixels,9,24,new[] {"###.","#..#","#..#","###.","#.#.","#..#"});
            Orientation(pixels,179,24,new[] {"#...","#...","#...","#...","#...","####"});
            return pixels;
        }

        private static void Orientation(byte[] pixels, int left, int top, string[] rows)
        {
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                    if (rows[y][x] == '#') pixels[(top + y) * Width + left + x] = 1;
        }

        private static Rect ImageRect(Rect bounds)
        {
            float scale = Math.Max(0f, Math.Min(bounds.width / Width, bounds.height / Height));
            float w = Width * scale, h = Height * scale;
            return new Rect(bounds.x + (bounds.width - w) * .5f, bounds.y + (bounds.height - h) * .5f, w, h);
        }

        public static BodyPart HitTest(Rect bounds, Vector2 point, LimbLoss loss = LimbLoss.None)
        {
            Rect image = ImageRect(bounds);
            if (image.width <= 0 || image.height <= 0 || !image.Contains(point)) return BodyPart.None;
            int x = Math.Min(Width - 1, (int)((point.x - image.x) * Width / image.width));
            int y = Math.Min(Height - 1, (int)((point.y - image.y) * Height / image.height));
            return PublicShape(loss)[y * Width + x];
        }

        private static int CenterX(Segment part, LimbLoss loss) =>
            part.Part == BodyPart.RightForearm && loss == LimbLoss.RightForearm ? 39 : part.X;

        private static int CenterY(Segment part, LimbLoss loss) =>
            part.Part == BodyPart.LeftLowerLeg && loss == LimbLoss.LeftLowerLeg ? 145 : part.Y;

        public static Vector2 Center(Rect bounds, BodyPart part, LimbLoss loss = LimbLoss.None)
        {
            Rect image = ImageRect(bounds);
            foreach (Segment segment in Figure)
                if (segment.Part == part)
                {
                    int x = CenterX(segment,loss), y = CenterY(segment,loss);
                    if (PublicShape(loss)[y*Width+x] != part) break;
                    return new Vector2 { x = image.x + image.width * (x + .5f) / Width,
                        y = image.y + image.height * (y + .5f) / Height };
                }
            return new Vector2 { x = bounds.x - 1, y = bounds.y - 1 };
        }

        public void Draw(Rect bounds, BodyPart selected, Func<BodyPart, PartInjury> observed,
            BodyPart examFocus = BodyPart.None, LimbLoss loss = LimbLoss.None)
        {
            if (bounds.width <= 0 || bounds.height <= 0) return;
            bool dirty = texture == null || previousSelection != selected || previousExamFocus != examFocus || previousLoss != loss;
            for (int i = 0; i < Figure.Length; i++)
            {
                PartInjury current = observed == null ? PartInjury.None : observed(Figure[i].Part);
                if (marks[i] != current) dirty = true;
                marks[i] = current;
            }
            if (dirty)
            {
                previousSelection = selected;
                previousExamFocus = examFocus;
                previousLoss = loss;
                var map = PublicShape(loss);
                RenderPublicRaster(selected,marks,raster,map,loss);
                if (examFocus != BodyPart.None)
                {
                    for (int y = 1; y < Height-1; y++)
                        for (int x = 1; x < Width-1; x++)
                        {
                            int index = y*Width+x;
                            if (map[index] == BodyPart.None &&
                                (map[index-1] == examFocus || map[index+1] == examFocus ||
                                 map[index-Width] == examFocus || map[index+Width] == examFocus))
                                raster[index] = 1;
                        }
                }
                for (int y = 0; y < Height; y++)
                    for (int x = 0; x < Width; x++)
                        upload[(Height - 1 - y) * Width + x] = raster[y * Width + x] == 0 ? Black : White;
                if (texture == null)
                {
                    texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
                    texture.filterMode = FilterMode.Point;
                    texture.wrapMode = TextureWrapMode.Clamp;
                }
                texture.SetPixels32(upload);
                texture.Apply(false, false);
            }
            var old = GUI.color;
            GUI.color = new Color(0,0,0,1);
            GUI.DrawTexture(bounds, Texture2D.whiteTexture, ScaleMode.StretchToFill, false);
            GUI.color = new Color(1,1,1,1);
            GUI.DrawTexture(ImageRect(bounds), texture, ScaleMode.StretchToFill, false);
            GUI.color = old;
        }

        private static void RenderPublicRaster(BodyPart selected, PartInjury[] conditions, byte[] result, BodyPart[] map, LimbLoss loss)
        {
            var outline = loss == LimbLoss.RightForearm ? ArmLossMaster : loss == LimbLoss.LeftLowerLeg ? LegLossMaster : Master;
            Array.Copy(outline,result,outline.Length);
            if (selected != BodyPart.None)
                for (int i = 0; i < result.Length; i++)
                    if (map[i] == selected) result[i] = 1;

            for (int i = 0; i < Figure.Length; i++)
            {
                Segment part = Figure[i];
                PartInjury marks = conditions[i];
                int x = CenterX(part,loss), y = CenterY(part,loss);
                bool bleed = (marks & PartInjury.Bleeding) != 0, broken = (marks & PartInjury.Fracture) != 0;
                byte ink = (byte)(part.Part == selected ? 0 : 1);
                if ((marks & PartInjury.Water) != 0) Glyph(result,map,part.Part,x,y,ink,Ripples);
                if ((marks & (PartInjury.Burn | PartInjury.InfectedWound)) != 0)
                    Glyph(result,map,part.Part,x,y,ink,(marks & PartInjury.Dressed)!=0 ? Dressing : Flame);
                if ((marks & PartInjury.Dislocation) != 0)
                    Glyph(result,map,part.Part,x,y,ink,(marks & PartInjury.Reduced)!=0 ? Reduced : Displaced);
                if (bleed) Glyph(result,map,part.Part,x - (broken ? 5 : 0),y,ink,
                    (marks & PartInjury.Dressed) != 0 ? Dressing : Drop);
                if (broken) Glyph(result,map,part.Part,x + (bleed ? 5 : 0),y,ink,
                    (marks & PartInjury.Splinted) != 0 ? Splint :
                    bleed || part.Part == BodyPart.LeftFoot || part.Part == BodyPart.RightFoot ? CompactBreak : Break);
            }
        }

        private static void Glyph(byte[] pixels, BodyPart[] map, BodyPart part, int centerX, int centerY, byte ink, string[] rows)
        {
            int firstY = centerY - rows.Length / 2;
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                {
                    int index = (firstY + y) * Width + centerX - rows[y].Length / 2 + x;
                    if (map[index] == part) pixels[index] = rows[y][x] == '#' ? ink : (byte)(1 - ink);
                }
        }

        public void Dispose()
        {
            if (texture != null) UnityEngine.Object.Destroy(texture);
            texture = null;
        }
    }
}
