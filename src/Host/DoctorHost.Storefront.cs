using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        private GameObject bedsideSign;
        private TextMeshProUGUI signText;
        private string signLocale;
        private GameItem openedRack;
        private MachineryButton rackBack;

        private static bool AwayFromShop => MapUIManager.Instance != null &&
            (MapUIManager.Instance.IsInTransit || MapUIManager.Instance.IsOutside);

        private bool RackWindowOpen
        {
            get
            {
                if (openedRack == null) return false;
                if (openedRack.contentWindow != null && openedRack.contentWindow.IsVisible()) return true;
                ClearRackBack();
                return false;
            }
        }

        public void RefreshLauncher()
        {
            if (bedsideSign != null)
            {
                bedsideSign.SetActive(false);
                Destroy(bedsideSign);
            }
            bedsideSign = null;
            signText = null;
            ClearRackBack();
        }

        private bool StorefrontAvailable()
        {
            if (!shopLoaded || doctorStore == null || HoldCounterDialogue || AwayFromShop) return false;
            StoreUIManager ui = StoreUIManager.Instance;
            if (ui == null || ui.inventoryCanvas == null || !ui.inventoryCanvas.activeInHierarchy ||
                ui.isShootingMode || ui.isMagnifyingMode || StoreUIManager.IsAnyTyping()) return false;
            if (ui.controlHintOverlay != null && ui.controlHintOverlay.activeInHierarchy ||
                ui.closeShutterConfirmationPanel != null && ui.closeShutterConfirmationPanel.activeInHierarchy ||
                ui.gameOptionUIManager != null && ui.gameOptionUIManager.IsOpen ||
                ui.escapeUIManager != null && ui.escapeUIManager.menuPanel.activeInHierarchy) return false;
            return !RackWindowOpen;
        }

        private void UpdateStorefront()
        {
            bool visible = !failed && (bedside == null || !bedside.Visible) && StorefrontAvailable();
            if (visible && bedsideSign == null) CreateBedsideSign(StoreUIManager.Instance);
            if (bedsideSign == null) return;
            if (bedsideSign.activeSelf != visible) bedsideSign.SetActive(visible);
            if (!visible) return;
            PlaceBedsideSign((RectTransform)bedsideSign.transform);
            if (signLocale != Texts.Locale) SetSignText();
        }

        private static void PlaceBedsideSign(RectTransform sign)
        {
            var parent = (RectTransform)sign.parent;
            bool sinkInstalled = EmporiumEntry.IsWaterTapUnlocked();
            float left = sinkInstalled ? .098f : .126f;
            float top = .463f;
            var display = EmporiumEntry.Instance?.showcaseWindow?.rectTransform;
            if (sinkInstalled)
            {
                // The sink fills the wall under the case. Use the space below it and left of the counter.
                top = .359f;
            }
            else if (display != null && parent.rect.height > 0f)
            {
                var canvas = parent.GetComponentInParent<Canvas>();
                Camera canvasCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ?
                    canvas.worldCamera : null;
                var displayCanvas = display.GetComponentInParent<Canvas>();
                Camera displayCamera = displayCanvas != null && displayCanvas.renderMode != RenderMode.ScreenSpaceOverlay ?
                    displayCanvas.worldCamera : null;
                var lowerEdge = RectTransformUtility.WorldToScreenPoint(displayCamera,
                    display.TransformPoint(new Vector3(display.rect.center.x,display.rect.yMin,0f)));
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,lowerEdge,canvasCamera,out var local))
                {
                    float displayBottom = (local.y-parent.rect.yMin)/parent.rect.height;
                    if (displayBottom > .40f && displayBottom < .76f)
                        top = Mathf.Min(.558f,displayBottom-.022f);
                }
            }
            var min = new Vector2(left,top-.036f);
            var max = new Vector2(left+.092f,top);
            if (sign.anchorMin != min) sign.anchorMin = min;
            if (sign.anchorMax != max) sign.anchorMax = max;
        }

        private void CreateBedsideSign(StoreUIManager ui)
        {
            // The game treats every active child of its paper canvas as a window to close with Esc.
            // Put the sign behind the inventory windows and their blocker on the raycast-enabled shop canvas.
            bedsideSign = new GameObject("Doctor - bedside wall sign", typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)bedsideSign.transform;
            rect.SetParent(ui.inventoryCanvas.transform, false);
            rect.SetAsFirstSibling();
            // Keep the sign clear of the showcase and sink upgrades.
            PlaceBedsideSign(rect);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            Image plate = bedsideSign.GetComponent<Image>();
            plate.color = new Color32(49, 66, 66, 255);
            Button button = bedsideSign.GetComponent<Button>();
            button.targetGraphic = plate;
            ColorBlock tint = button.colors;
            tint.normalColor = Color.white;
            tint.highlightedColor = new Color(1.32f, 1.42f, 1.34f);
            tint.colorMultiplier = 1.15f;
            tint.fadeDuration = .06f;
            button.colors = tint;
            button.onClick.AddListener(OpenTraining);
            Color32 edge = new Color32(150, 158, 138, 255), ink = new Color32(219, 223, 184, 255);
            Stripe("Upper lip", 0, .92f, 1, 1, edge);
            Stripe("Lower lip", 0, 0, 1, .09f, new Color32(29, 36, 38, 255));
            Stripe("Cross horizontal", .06f, .40f, .22f, .61f, ink);
            Stripe("Cross vertical", .115f, .20f, .165f, .81f, ink);
            var lettering = new GameObject("Lettering", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            var labelRect = (RectTransform)lettering.transform;
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = new Vector2(.26f, .10f);
            labelRect.anchorMax = new Vector2(.96f, .91f);
            labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
            signText = lettering.GetComponent<TextMeshProUGUI>();
            if (ui.versionTMP != null && ui.versionTMP.font != null) signText.font = ui.versionTMP.font;
            signText.alignment = TextAlignmentOptions.Center;
            signText.enableAutoSizing = true;
            signText.fontSizeMin = 4; signText.fontSizeMax = 48;
            signText.enableWordWrapping = false;
            signText.color = ink;
            signText.raycastTarget = false;
            SetSignText();
        }

        private void Stripe(string name, float x1, float y1, float x2, float y2, Color color)
        {
            var stripe = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)stripe.transform;
            rect.SetParent(bedsideSign.transform, false);
            rect.anchorMin = new Vector2(x1, y1);
            rect.anchorMax = new Vector2(x2, y2);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = stripe.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        private void SetSignText()
        {
            signLocale = Texts.Locale;
            var fonts = FontLoader.Instance;
            if (fonts != null)
            {
                var font = signLocale == "ko" ? fonts.koreanFont :
                    signLocale == "ja" ? fonts.japaneseFont :
                    signLocale == "zh" ? fonts.simplifiedChineseFont : fonts.tektur;
                if (font != null) signText.font = font;
            }
            signText.text = Texts.T("BEDSIDE");
        }

        private void OpenRackInventory()
        {
            if (doctorStore == null || ItemMouseDoubleClickHandler.current == null) return;
            foreach (GameItem item in DoctorKit.StockItems())
            {
                if (item.identifier != DoctorKit.Rack || item.contentWindow == null) continue;
                bedside.Visible = false;
                SetInputShield(false);
                ClearRackBack();
                openedRack = item;
                var center = new Vector2(Screen.width * .5f, Screen.height * .55f);
                if (item.contentWindow.IsVisible()) item.contentWindow.ToFront(false);
                else ItemMouseDoubleClickHandler.current.OpenContentAction(item, center);
                if (item.contentWindow.IsVisible())
                {
                    rackBack = new MachineryButton(Texts.T("Return to bedside"),ReturnFromRack);
                    item.contentWindow.AddHeaderButton(rackBack);
                }
                return;
            }
        }

        private void ReturnFromRack()
        {
            if (openedRack?.contentWindow?.IsVisible() != true || AwayFromShop || HoldCounterDialogue) return;
            openedRack.CloseContentWindow(false);
            ClearRackBack();
            OpenTraining();
        }

        private void ClearRackBack()
        {
            if (rackBack != null)
            {
                var handler = rackBack.handler;
                if (handler != null)
                {
                    openedRack?.contentWindow?.RemoveHeaderButton(rackBack);
                    if (handler != null) Destroy(handler.gameObject);
                }
                rackBack = null;
            }
            openedRack = null;
        }
    }
}
