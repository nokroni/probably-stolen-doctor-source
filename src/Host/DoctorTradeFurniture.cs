using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorTradeFurniture
    {
        private static Sprite counterArt, cabinetArt;
        private static Fixture counter, cabinet;

        internal static void Bind(LoadedMod mod)
        {
            mod.PaperSprites.TryGetValue("doctor_night_trade_counter", out counterArt);
            mod.PaperSprites.TryGetValue("doctor_night_trade_cabinet", out cabinetArt);
            if (counterArt != null) counterArt.texture.filterMode = FilterMode.Point;
            if (cabinetArt != null) cabinetArt.texture.filterMode = FilterMode.Point;
        }

        internal static void Show(EmporiumEntry shop)
        {
            Hide();
            cabinet = Fixture.Place(shop.frontInvWindow, shop.frontInvinvElement, cabinetArt,
                new Rect(9, 15, 112, 168), "doctor-supply-cabinet");
            counter = Fixture.Place(shop.backInvWindow, shop.backInvinvElement, counterArt,
                new Rect(69, 10, 144, 32), "doctor-checkout-counter");
            counter?.ShowBareWorktop();
            cabinet?.Sign(new Rect(18, 15, 89, 8), Texts.T("Dressings & tools"));
            cabinet?.Sign(new Rect(18, 71, 89, 8), Texts.T("Medicines"));
            cabinet?.Sign(new Rect(18, 127, 89, 8), Texts.T("Resuscitation & fluids"));
            counter?.Sign(new Rect(96, 43, 67, 9), Texts.T("Checkout counter"), true);
            Align();
        }

        internal static void Align()
        {
            cabinet?.Align();
            counter?.Align();
        }

        internal static void Hide()
        {
            cabinet?.Remove();
            counter?.Remove();
            cabinet = counter = null;
        }

        private sealed class Fixture
        {
            private readonly PixelWindow window;
            private readonly GameGridInventory grid;
            private readonly RectTransform parent, root;
            private readonly Rect activeArea;
            private readonly Vector2 artSize;
            private readonly string priorTitle;
            private readonly Dictionary<Image, Material> backingMaterials = new Dictionary<Image, Material>();
            private Material unpainted;

            private Fixture(PixelWindow window, GameGridInventory grid, Sprite art, Rect area, string name)
            {
                this.window = window;
                this.grid = grid;
                activeArea = area;
                artSize = art.rect.size;
                priorTitle = window.titleString;
                // The native translucent grid receives drops. Furniture paints underneath it.
                if (!string.IsNullOrEmpty(priorTitle)) window.SetTitle(string.Empty);

                // The bag and tablet must draw over the counter front. The furniture sits behind
                // every native inventory window and outside their masks, in the same canvas.
                parent = (RectTransform)window.handler.rectTransform.parent;
                var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
                root = (RectTransform)obj.transform;
                root.SetParent(parent, false);
                root.SetAsFirstSibling();
                root.anchorMin = root.anchorMax = root.pivot = new Vector2(0, 1);
                var image = obj.GetComponent<Image>();
                image.sprite = art;
                image.raycastTarget = false;
            }

            internal static Fixture Place(PixelWindow window, GameGridInventory grid, Sprite art, Rect area, string name)
            {
                if (art == null || grid?.inner?.rectTransform == null ||
                    !(window?.handler?.rectTransform?.parent is RectTransform)) return null;
                return new Fixture(window, grid, art, area, name);
            }

            internal void Align()
            {
                if (root == null || parent == null || grid.inner == null) return;
                var cells = grid.inner.rectTransform;
                Rect bounds = cells.rect;
                // The inventory's full 18×4 (or 14×21) area is drawn into the matching patch
                // of the pixel artwork. Window padding, UI scale and aspect ratio are already
                // included in the two native corners.
                var topLeft = parent.InverseTransformPoint(cells.TransformPoint(new Vector3(bounds.xMin, bounds.yMax)));
                var bottomRight = parent.InverseTransformPoint(cells.TransformPoint(new Vector3(bounds.xMax, bounds.yMin)));
                float sx = (bottomRight.x - topLeft.x) / activeArea.width;
                float sy = (topLeft.y - bottomRight.y) / activeArea.height;
                if (sx <= 0 || sy <= 0) return;
                root.sizeDelta = new Vector2(artSize.x * sx, artSize.y * sy);
                root.localPosition = new Vector3(topLeft.x - activeArea.x * sx, topLeft.y + activeArea.y * sy, 0);
            }

            internal void ShowBareWorktop()
            {
                // The native window and grid still handle drops. Only their backing images
                // stop writing colour. Items and per-cell hover highlights keep their materials.
                unpainted = new Material(Graphic.defaultGraphicMaterial) { hideFlags = HideFlags.HideAndDontSave };
                unpainted.SetInt("_ColorMask", 0);
                HideBackingPaint(window.handler.rectTransform, window.inner.rectTransform);
                HideBackingPaint(grid.handler.rectTransform, grid.inner.rectTransform);
            }

            private void HideBackingPaint(RectTransform frame, RectTransform contents)
            {
                for (int i = 0; i < frame.childCount; i++)
                {
                    var child = frame.GetChild(i);
                    if (child == contents) continue;
                    var image = child.GetComponent<Image>();
                    if (image == null || !image.isActiveAndEnabled || backingMaterials.ContainsKey(image)) continue;
                    backingMaterials.Add(image, image.material == image.defaultMaterial ? null : image.material);
                    image.material = unpainted;
                }
            }

            internal void Sign(Rect plate, string caption, bool centered = false)
            {
                var obj = new GameObject("engraving", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
                var rect = (RectTransform)obj.transform;
                rect.SetParent(root, false);
                rect.anchorMin = new Vector2(plate.xMin / artSize.x, 1 - plate.yMax / artSize.y);
                rect.anchorMax = new Vector2(plate.xMax / artSize.x, 1 - plate.yMin / artSize.y);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var text = obj.GetComponent<TextMeshProUGUI>();
                var fonts = FontLoader.Instance;
                if (fonts != null) text.font = Texts.Japanese ? fonts.japaneseFont :
                    Texts.Chinese ? fonts.simplifiedChineseFont : fonts.notoSans;
                text.fontSize = 11;
                if (Texts.Japanese)
                {
                    text.enableAutoSizing = true;
                    text.fontSizeMin = 6;
                    text.fontSizeMax = 11;
                    text.overflowMode = TextOverflowModes.Truncate;
                }
                text.alignment = centered ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
                text.enableWordWrapping = false;
                text.raycastTarget = false;
                text.color = new Color32(245, 234, 205, 255);
                text.text = caption;
            }

            internal void Remove()
            {
                foreach (var entry in backingMaterials)
                    if (entry.Key != null && entry.Key.material == unpainted)
                        entry.Key.material = entry.Value;
                if (unpainted != null) Object.Destroy(unpainted);
                if (root != null) Object.Destroy(root.gameObject);
                if (window?.handler != null && !string.IsNullOrEmpty(priorTitle)) window.SetTitle(priorTitle);
            }
        }
    }
}
