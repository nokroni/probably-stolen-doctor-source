using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProbablyStolenDoctor.UI
{
    /// <summary>Draw the game's SDF font atlases in the bedside's IMGUI paint order.</summary>
    internal sealed partial class BedsideTypography : IDisposable
    {
        private const int MaxTextRuns = 256;
        private const long MaxRasterBytes = 32 * 1024 * 1024;
        private readonly struct RunKey : IEquatable<RunKey>
        {
            public readonly string Text;
            public readonly TMP_FontAsset Font;
            public readonly float Width, Height;
            public readonly TextAnchor Alignment;
            public readonly Color32 Ink;
            public readonly bool Fit, Button;
            public readonly bool FitOverflow;
            private readonly (int Size, bool Wrap, bool Rich, FontStyle Style) _style;

            public RunKey(string text, TMP_FontAsset font, float width, float height, GUIStyle style, Color32 ink, bool fit,
                bool button, bool fitOverflow)
            {
                Text = text;
                Font = font;
                Width = width;
                Height = height;
                Alignment = style.alignment;
                Ink = ink;
                Fit = fit;
                Button = button;
                FitOverflow = fitOverflow;
                _style = (style.fontSize,style.wordWrap,style.richText,style.fontStyle);
            }

            public bool Equals(RunKey other) => Text == other.Text && Font == other.Font && Width == other.Width &&
                Height == other.Height && Alignment == other.Alignment && Ink.Equals(other.Ink) &&
                Fit == other.Fit && Button == other.Button && FitOverflow == other.FitOverflow && _style == other._style;
            public override bool Equals(object obj) => obj is RunKey other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(Text,Font,Width,Height,Alignment,Ink,_style,(Fit,Button,FitOverflow));
        }

        private readonly Dictionary<RunKey, LinkedListNode<(RunKey Key, (Mesh Mesh, Material Material)[] Meshes)>> _runs = new();
        private readonly LinkedList<(RunKey Key, (Mesh Mesh, Material Material)[] Meshes)> _recent = new();
        private readonly Dictionary<RunKey, float> _measurements = new();
        private readonly Dictionary<Material, Material> _materials = new();
        private readonly Dictionary<RunKey, (RenderTexture Texture,int LastFrame)> _scaledRuns = new();
        private long _rasterBytes;
        private readonly GUIContent _buttonFace = new GUIContent();
        private GameObject _layoutRoot;
        private TextMeshProUGUI _layout;
        internal Font FallbackFont { get; set; }

        // The immediate-mode mesh can be clipped on an enlarged ward. Composite its native
        // glyphs through the same GUI transform as the control face at that scale.

        private readonly struct GuiFace : IDisposable
        {
            private readonly GUIStyle _style;
            private readonly Font _previous;

            public GuiFace(GUIStyle style, TMP_FontAsset asset, Font fallback)
            {
                _previous = style.font;
                Font source = asset == null ? null : asset.sourceFontFile;
                if (source == null) source = fallback;
                _style = source != null && source != _previous ? style : null;
                if (_style != null) _style.font = source;
            }

            public void Dispose() { if (_style != null) _style.font = _previous; }
        }

        public void Label(Rect rect, string text, GUIStyle style, bool chinese, bool display, bool fit = false,
            bool outline = false, bool device = false) => PaintLabel(rect,text,style,chinese,display,fit,outline,button:false,device);

        public void ButtonLabel(Rect rect,string text,GUIStyle style,bool chinese,bool outline = false,bool fit = false) =>
            PaintLabel(rect,text,style,chinese,display:false,fit,outline,button:true,device:false);

        private void PaintLabel(Rect rect,string text,GUIStyle style,bool chinese,bool display,bool fit,bool outline,bool button,bool device)
        {
            if (Event.current.type != EventType.Repaint || String.IsNullOrWhiteSpace(text)) return;
            // The final TMP mesh can lose a line even after the width/height
            // estimate fits. Refit only on actual truncation in any language.
            bool fitOverflow = !device;
            // Numerals, channel labels and units keep the instrument face. Status messages
            // use the matching script font, even on a shared defibrillator trace.
            if (device && Texts.EastAsian)
                foreach (char glyph in text)
                    if (glyph >= '\u3000') { device = false; chinese = Texts.Chinese; break; }
            var font = ResolveFont(chinese,display,button,device);
            if (!chinese && fit && font != null && !HasDisplaySymbols(font,text))
            {
                font = ResolveFont(false,false,device:device);
                if (font != null && !HasDisplaySymbols(font,text)) font = null;
            }
            if (CanDraw(font))
            {
                if (outline) DrawSdfOutline(rect,text,style,font,fit,button,fitOverflow);
                if (Draw(rect,text,style,style.normal.textColor,font,fit,button,fitOverflow)) return;
            }
            using (new GuiFace(style,font,FallbackFont))
            {
                text = GuiSubscriptFallback(text,style.font);
                if (fit)
                {
                    var content = new GUIContent(text);
                    style = new GUIStyle(style) { wordWrap = false };
                    style.fontSize = FitSize(style.fontSize,style.CalcSize(content),rect.width,rect.height);
                }
                else if (button || fitOverflow)
                {
                    style = new GUIStyle(style);
                    FitGuiButton(style,new GUIContent(text),rect);
                }
                if (outline) DrawGuiShadow(rect,text,style,outline:true);
                GUI.Label(rect,text,style);
            }
        }

        public bool Button(Rect rect, GUIContent content, GUIStyle style, bool chinese, Vector2 pointer, bool shadow = false,
            bool outline = false)
        {
            if (String.IsNullOrEmpty(content.text)) return GUI.Button(rect,content,style);
            var font = ResolveFont(chinese,display:false,button:true);
            if (!CanDraw(font))
            {
                using (new GuiFace(style,font,FallbackFont))
                {
                    int originalSize = style.fontSize;
                    string caption = content.text;
                    try
                    {
                        content.text = GuiSubscriptFallback(caption,style.font);
                        if (Event.current.type == EventType.Repaint) FitGuiButton(style,content,rect);
                        if ((shadow || outline) && Event.current.type == EventType.Repaint && !String.IsNullOrEmpty(content.text))
                            DrawGuiShadow(rect,content.text,style,outline);
                        return GUI.Button(rect,content,style);
                    }
                    finally
                    {
                        content.text = caption;
                        if (style.fontSize != originalSize) style.fontSize = originalSize;
                    }
                }
            }
            // Keep the native button and its tooltip. Only its lettering is supplied by TMP.
            _buttonFace.tooltip = content.tooltip;
            bool pressed = GUI.Button(rect,_buttonFace,style);
            if (Event.current.type == EventType.Repaint)
            {
                Color ink = !GUI.enabled || !rect.Contains(pointer) ? style.normal.textColor :
                    GUIUtility.hotControl != 0 ? style.active.textColor : style.hover.textColor;
                if (ink.a == 0) ink = style.normal.textColor;
                if (!GUI.enabled) ink.a *= .82f;
                if (outline) DrawSdfOutline(rect,content.text,style,font,fit:false,button:true);
                else if (shadow)
                    Draw(ShadowRect(rect),content.text,style,CaptionShadow,font,button:true);
                if (!Draw(rect,content.text,style,ink,font,button:true))
                {
                    using (new GuiFace(style,font,FallbackFont))
                    {
                        string caption = GuiSubscriptFallback(content.text,style.font);
                        var fallback = new GUIStyle(style);
                        fallback.normal.textColor = ink;
                        FitGuiButton(fallback,new GUIContent(caption),rect);
                        if (outline) DrawGuiShadow(rect,caption,fallback,outline:true);
                        GUI.Label(rect,caption,fallback);
                    }
                }
            }
            return pressed;
        }

        private static readonly Color CaptionShadow = new Color(.045f,.064f,.056f,.95f);
        private static readonly Vector2[] CaptionOutlineOffsets =
        {
            new(-1.5f,0), new(1.5f,0), new(0,-1.5f), new(0,1.5f),
            new(-1,-1), new(-1,1), new(1,-1), new(1,1)
        };

        private static Rect ShadowRect(Rect rect) => new Rect(rect.x,rect.y+1.5f,rect.width,rect.height);

        private static Rect OffsetCaption(Rect rect,Vector2 offset) =>
            new Rect(rect.x+offset.x,rect.y+offset.y,rect.width,rect.height);

        private void DrawSdfOutline(Rect rect,string text,GUIStyle style,TMP_FontAsset font,bool fit,bool button,bool fitOverflow = false)
        {
            foreach (Vector2 offset in CaptionOutlineOffsets)
                Draw(OffsetCaption(rect,offset),text,style,CaptionShadow,font,fit,button,fitOverflow);
        }

        private static void DrawGuiShadow(Rect rect,string text,GUIStyle style,bool outline)
        {
            Color ink = style.normal.textColor;
            style.normal.textColor = CaptionShadow;
            try
            {
                if (outline)
                {
                    foreach (Vector2 offset in CaptionOutlineOffsets)
                        GUI.Label(OffsetCaption(rect,offset),text,style);
                }
                else GUI.Label(ShadowRect(rect),text,style);
            }
            finally { style.normal.textColor = ink; }
        }

        private static string GuiSubscriptFallback(string text, Font font) =>
            text != null && text.IndexOf('₂') >= 0 && (font == null || !font.HasCharacter('₂')) ? text.Replace('₂','2') : text;

        // A missing glyph becomes a space in TMP, skewing the measured width.
        // Body copy must be measured with the same fallback it is drawn with.
        private static string BodyCaption(string text, TMP_FontAsset font) =>
            text != null && text.IndexOf('₂') >= 0 && !font.HasCharacter('₂',true,true) ? text.Replace('₂','2') : text;

        private static void FitGuiButton(GUIStyle style, GUIContent content, Rect rect)
        {
            if (!style.wordWrap)
            {
                style.fontSize = FitSize(style.fontSize,style.CalcSize(content),rect.width,rect.height);
                return;
            }
            var preferred = style.CalcSize(content);
            if (!content.text.Contains("\n") && preferred.x < rect.width - 1 && preferred.y <= rect.height) return;
            // IMGUI's measured line box ends above the rasterized lower edge of a descender.
            // Leave a little space for that ink and the button bevel when two lines share a key.
            while (style.fontSize > 1 &&
                   style.CalcHeight(content,rect.width) + Mathf.Ceil(style.fontSize*.25f) > rect.height)
                style.fontSize--;
        }

        public float MeasureHeight(GUIStyle style, GUIContent content, float width, bool chinese)
        {
            var font = ResolveFont(chinese, false);
            if (!CanDraw(font))
            {
                using (new GuiFace(style,font,FallbackFont)) return style.CalcHeight(content,width);
            }
            return PreferredSize(content.text,style,font,Mathf.Max(1,width-style.padding.horizontal)) + style.padding.vertical;
        }

        public float MeasureWidth(GUIStyle style, GUIContent content, bool chinese)
        {
            var font = ResolveFont(chinese, false);
            if (!CanDraw(font))
            {
                using (new GuiFace(style,font,FallbackFont)) return style.CalcSize(content).x;
            }
            return PreferredSize(content.text,style,font,0) + style.padding.horizontal;
        }

        // Repeated bedside captions use the same native layout on successive IMGUI passes.
        // Store the measurement without padding so a style can reuse the layout at the same content width.
        private float PreferredSize(string text,GUIStyle style,TMP_FontAsset font,float contentWidth)
        {
            var key = new RunKey(text,font,contentWidth,0,style,default,fit:false,button:false,fitOverflow:false);
            if (_measurements.TryGetValue(key,out float size)) return size;
            Configure(font,style);
            text = BodyCaption(text,font);
            size = contentWidth == 0 ? _layout.GetPreferredValues(text).x :
                _layout.GetPreferredValues(text,contentWidth,0).y;
            if (_measurements.Count == MaxTextRuns) _measurements.Clear();
            _measurements.Add(key,size);
            return size;
        }

        private static TMP_FontAsset ResolveFont(bool chinese,bool display,bool button = false,bool device = false)
        {
            var fonts = FontLoader.Instance;
            if (fonts == null) return null;
            if (Texts.Korean && !device && fonts.koreanFont != null) return fonts.koreanFont;
            if (Texts.Japanese && !device && fonts.japaneseFont != null) return fonts.japaneseFont;
            // Use the native dialogue face for Chinese body text, headings and controls.
            if (chinese) return fonts.simplifiedChineseFont;
            if (button && fonts.lubrifont != null) return fonts.lubrifont;
            return display && fonts.tektur_Bold != null ? fonts.tektur_Bold : fonts.notoSans;
        }

        internal static Font NativeBodySource(bool chinese) => ResolveFont(chinese,false)?.sourceFontFile;

        private static bool CanDraw(TMP_FontAsset font) =>
            font != null && font.material != null && font.material.shader != null && font.material.shader.isSupported;

        private static bool HasDisplaySymbols(TMP_FontAsset font,string text)
        {
            foreach (char glyph in text)
                if (glyph > '\u007f' && glyph != '₂' && !font.HasCharacter(glyph,true,true)) return false;
            return true;
        }

        private static int FitSize(int size,Vector2 measured,float width,float height)
        {
            float scale = Mathf.Min(1,Mathf.Min(width/Mathf.Max(1,measured.x),height/Mathf.Max(1,measured.y)));
            return Mathf.Max(1,Mathf.FloorToInt(size*scale));
        }

        private void Configure(TMP_FontAsset font, GUIStyle style)
        {
            if (_layout == null)
            {
                // A disabled canvas provides native TMP layout without submitting a second UI layer.
                _layoutRoot = new GameObject("Doctor native text layout",typeof(RectTransform),typeof(Canvas));
                _layoutRoot.hideFlags = HideFlags.HideAndDontSave;
                _layoutRoot.GetComponent<Canvas>().enabled = false;
                var text = new GameObject("Text",typeof(RectTransform),typeof(TextMeshProUGUI));
                text.transform.SetParent(_layoutRoot.transform,false);
                _layout = text.GetComponent<TextMeshProUGUI>();
                _layout.rectTransform.pivot = new Vector2(0,1);
                _layout.raycastTarget = false;
                _layout.enableAutoSizing = false;
                _layout.overflowMode = TextOverflowModes.Truncate;
                _layout.parseCtrlCharacters = false;
            }
            _layout.font = font;
            _layout.fontSize = style.fontSize;
            _layout.fontStyle = FontWeight(style.fontStyle);
            _layout.enableWordWrapping = style.wordWrap;
            _layout.richText = style.richText;
        }

        private bool Draw(Rect rect, string text, GUIStyle style, Color ink, TMP_FontAsset font, bool fit = false, bool button = false,
            bool fitOverflow = false)
        {
            Rect bounds = style.padding.Remove(rect);
            float width = Mathf.Floor(bounds.width);
            if (width < 1 || bounds.height < 1) return false;

            // The native font's ascender/descender metrics need space even for compact single-line labels.
            float height = Mathf.Floor(fit || fitOverflow ? bounds.height : Mathf.Max(bounds.height,style.fontSize * 1.35f));
            int vertical = (int)style.alignment / 3;
            float top = bounds.y - (height-bounds.height)*vertical*.5f;
            var key = new RunKey(text,font,width,height,style,ink,fit,button,fitOverflow);
            var meshes = GetMeshes(key,style);
            if (meshes == null) return false;
            float left = bounds.x + style.contentOffset.x;
            top += style.contentOffset.y;
            if (NeedsGlyphRaster(GUI.matrix))
            {
                RenderTexture raster = ScaledRun(key,meshes);
                if (raster == null) return false;
                GUI.DrawTexture(new Rect(left-RasterMargin,top-RasterMargin,
                    (float)raster.width/RasterScale,(float)raster.height/RasterScale),raster);
                return true;
            }

            // TMP uses +Y up and IMGUI uses +Y down. Preserve the bedside's letterbox transform.
            Matrix4x4 matrix = GUI.matrix * Matrix4x4.TRS(
                new Vector3(left,top,0),Quaternion.identity,new Vector3(1,-1,1));
            return PaintMeshes(meshes,matrix,Screen.width,Screen.height);
        }

        private RenderTexture ScaledRun(RunKey key,(Mesh Mesh,Material Material)[] meshes)
        {
            int frame = Time.frameCount;
            if (_scaledRuns.TryGetValue(key,out var cached) && cached.Texture.IsCreated())
            {
                _scaledRuns[key] = (cached.Texture,frame);
                return cached.Texture;
            }
            ReleaseRaster(key);
            int width = Mathf.CeilToInt((key.Width+RasterMargin*2)*RasterScale);
            int height = Mathf.CeilToInt((key.Height+RasterMargin*2)*RasterScale);
            long bytes = (long)width*height*4;
            for (var older = _recent.First; _rasterBytes+bytes > MaxRasterBytes && older != null; older = older.Next)
                if (_scaledRuns.TryGetValue(older.Value.Key,out var entry) && entry.LastFrame != frame)
                    ReleaseRaster(older.Value.Key);
            if (_rasterBytes+bytes > MaxRasterBytes) return null;
            var raster = new RenderTexture(width,height,0,RenderTextureFormat.ARGB32)
            { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear };
            if (!raster.Create()) { UnityEngine.Object.Destroy(raster); return null; }
            try { PaintRaster(raster,meshes); }
            catch { UnityEngine.Object.Destroy(raster); throw; }
            _scaledRuns.Add(key,(raster,frame));
            _rasterBytes += bytes;
            return raster;
        }

        private void ReleaseRaster(RunKey key)
        {
            if (!_scaledRuns.Remove(key,out var entry)) return;
            _rasterBytes -= (long)entry.Texture.width*entry.Texture.height*4;
            UnityEngine.Object.Destroy(entry.Texture);
        }

        private static bool PaintMeshes((Mesh Mesh,Material Material)[] meshes,Matrix4x4 matrix,int width,int height)
        {
            bool drew = false;
            GL.PushMatrix();
            try
            {
                GL.LoadPixelMatrix(0,width,height,0);
                GL.modelview = Matrix4x4.identity;
                foreach (var mesh in meshes)
                {
                    if (!mesh.Material.SetPass(0)) continue;
                    Graphics.DrawMeshNow(mesh.Mesh,matrix);
                    drew = true;
                }
            }
            finally { GL.PopMatrix(); }
            return drew;
        }

        private (Mesh Mesh, Material Material)[] GetMeshes(RunKey key, GUIStyle style)
        {
            if (_runs.TryGetValue(key,out var cached))
            {
                _recent.Remove(cached);
                _recent.AddLast(cached);
                return cached.Value.Meshes;
            }

            Configure(key.Font,style);
            string text = key.Text;
            if (key.Fit)
            {
                _layout.enableWordWrapping = false;
                if (text.IndexOf('₂') >= 0)
                {
                    // Both title atlases have 2 but omit U+2082. Draw the unit with the same font.
                    text = text.Replace("₂","<sub>2</sub>");
                    _layout.richText = true;
                }
                _layout.fontSize = FitSize(style.fontSize,_layout.GetPreferredValues(text),key.Width,key.Height);
            }
            else text = BodyCaption(text,key.Font);
            _layout.rectTransform.sizeDelta = new Vector2(key.Width,key.Height);
            _layout.alignment = Alignment(key.Alignment);
            _layout.color = key.Ink;
            _layout.text = text;
            _layout.ForceMeshUpdate();
            // Keep regular wrapped keys at their authored size unless their native mesh loses text.
            if ((key.Button || key.FitOverflow) && _layout.isTextTruncated)
            {
                if ((key.Button || !style.wordWrap) && text.IndexOf('\n') < 0)
                {
                    _layout.enableWordWrapping = false;
                    Vector2 preferred = _layout.GetPreferredValues(text);
                    _layout.fontSize = FitSize(style.fontSize,preferred,key.Width-1,key.Height);
                    _layout.ForceMeshUpdate();
                }
                while (_layout.isTextTruncated && _layout.fontSize > 1)
                {
                    _layout.fontSize--;
                    _layout.ForceMeshUpdate();
                }
            }
            var info = _layout.textInfo;
            var meshes = new List<(Mesh, Material)>(info.materialCount);
            for (int index=0; index<info.materialCount; index++)
            {
                TMP_MeshInfo section = info.meshInfo[index];
                if (section.vertexCount == 0 || section.material == null) continue;
                var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                mesh.SetVertices(section.vertices,0,section.vertexCount);
                mesh.SetUVs(0,section.uvs0,0,section.vertexCount);
                mesh.SetUVs(1,section.uvs2,0,section.vertexCount);
                mesh.SetColors(section.colors32,0,section.vertexCount);
                mesh.SetIndices(section.triangles,0,section.vertexCount/4*6,MeshTopology.Triangles,0);
                meshes.Add((mesh,PaintMaterial(section.material)));
            }

            if (_runs.Count == MaxTextRuns)
            {
                var oldest = _recent.First.Value;
                Release(oldest.Meshes);
                ReleaseRaster(oldest.Key);
                _runs.Remove(oldest.Key);
                _recent.RemoveFirst();
            }
            var result = meshes.Count == 0 ? null : meshes.ToArray();
            _runs.Add(key,_recent.AddLast((key,result)));
            return result;
        }

        private Material PaintMaterial(Material source)
        {
            if (_materials.TryGetValue(source,out var copy)) return copy;
            copy = new Material(source) { hideFlags = HideFlags.HideAndDontSave };
            copy.SetInt("unity_GUIZTestMode",(int)CompareFunction.Always);
            copy.SetInt("_CullMode",(int)CullMode.Off);
            copy.DisableKeyword("UNITY_UI_CLIP_RECT");
            _materials.Add(source,copy);
            return copy;
        }

        private static TextAlignmentOptions Alignment(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
                case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
                case TextAnchor.MiddleLeft: return TextAlignmentOptions.Left;
                case TextAnchor.MiddleRight: return TextAlignmentOptions.Right;
                case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
                case TextAnchor.LowerRight: return TextAlignmentOptions.BottomRight;
                default: return TextAlignmentOptions.Center;
            }
        }

        private static FontStyles FontWeight(FontStyle style) => (FontStyles)(int)style;

        private static void Release((Mesh Mesh, Material Material)[] meshes)
        {
            if (meshes == null) return;
            foreach (var mesh in meshes) UnityEngine.Object.Destroy(mesh.Mesh);
        }

        public void Dispose()
        {
            _rasterCommands?.Release();
            _rasterCommands = null;
            foreach (var run in _recent) Release(run.Meshes);
            foreach (var material in _materials.Values) UnityEngine.Object.Destroy(material);
            foreach (var raster in _scaledRuns.Values) UnityEngine.Object.Destroy(raster.Texture);
            if (_layoutRoot != null) UnityEngine.Object.Destroy(_layoutRoot);
            _runs.Clear();
            _recent.Clear();
            _measurements.Clear();
            _materials.Clear();
            _scaledRuns.Clear();
            _rasterBytes = 0;
        }
    }
}
