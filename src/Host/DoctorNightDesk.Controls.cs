using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenDoctor.Host
{
    [HarmonyPatch(typeof(MapUIManager), "ShowStage")]
    internal static class DoctorNightDeskControls
    {
        private static GameObject clerk;
        private static Button returnButton;

        internal static bool HasReturn => returnButton != null;

        [HarmonyPostfix]
        internal static void AttachClerk(AfterhourLocation __0, SpriteRenderer ___stage)
        {
            if (__0.Id != DoctorNightDesk.Location || ___stage == null || ___stage.sprite == null || clerk != null) return;

            // The attendant is painted into the 200-pixels-per-unit stage, above the counter.
            clerk = new GameObject("doctor-night-clerk");
            clerk.transform.SetParent(___stage.transform,false);
            clerk.transform.localPosition = new Vector3(-.185f,.24f,0);
            clerk.AddComponent<BoxCollider2D>().size = new Vector2(1.28f,1.24f);
            clerk.AddComponent<DoctorNightClerkClick>();
            var hit = clerk.AddComponent<Interactable>();
            hit.isControlable = false;
            hit.doNotOutline = true;
            clerk.AddComponent<TooltipContainer>().content = Texts.T("Open trade tablet");
        }

        internal static void DockReturn(CustomUIWindow window,Vector2 anchor,Vector2 offset,CustomUIElement fallback = null)
        {
            var button = fallback?.button;
            if (button == null)
            {
                // The map appends a return button with its native warning and travel callback.
                var caption = LocHelper.GetLocalizedUI("afterhour_return_action");
                foreach (var label in window.root.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    if (label.text != caption) continue;
                    button = label.GetComponentInParent<Button>();
                    if (button != null) break;
                }
            }
            if (button == null || !(window.Rect.parent is RectTransform layer)) return;

            if (HasReturn && returnButton != button) Remove(returnButton.gameObject);
            returnButton = button;
            var text = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null) text.text = Texts.T("Return to shop");
            var rect = (RectTransform)button.transform;
            // Keep the exit outside the services window so closing or rebuilding that panel cannot move it.
            rect.SetParent(layer,false);
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = new Vector2(120,40);
        }

        internal static void Hide()
        {
            Remove(clerk);
            clerk = null;
            if (HasReturn) Remove(returnButton.gameObject);
            returnButton = null;
        }

        private static void Remove(GameObject target)
        {
            if (target == null) return;
            target.SetActive(false);
            Object.Destroy(target);
        }
    }
}
