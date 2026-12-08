using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyStolenDoctor.Host
{
    [HarmonyPatch]
    internal static class DoctorSpaceInput
    {
        private static bool BedsideOwnsSpace
        {
            get { return DoctorBackInput.Active?.OwnsSpace(Time.frameCount) == true; }
        }

        // The shop and phone poll the configurable advance_dialogue binding.
        [HarmonyPostfix, HarmonyPatch(typeof(KeyBindHelper), "GetKeyDown")]
        internal static void FilterKeyDown(string id, ref bool __result)
        {
            if (__result && BedsideOwnsSpace && KeyBindHelper.Get(id) == KeyCode.Space)
                __result = false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(KeyBindHelper), "GetKey")]
        internal static void FilterHeldKey(string id, ref bool __result)
        {
            FilterKeyDown(id, ref __result);
        }

        // InputActionManager dispatches raw presses and releases to its listeners.
        [HarmonyPostfix, HarmonyPatch(typeof(InputActionManager), "UpdateKeys")]
        internal static void FilterListenerKeys(ISet<KeyCode> ___tempKeysPressed, ISet<KeyCode> ___tempKeysReleased)
        {
            if (!BedsideOwnsSpace) return;
            ___tempKeysPressed.Remove(KeyCode.Space);
            ___tempKeysReleased.Remove(KeyCode.Space);
        }

        // The installed game's Unity Input Manager also binds Space to UI Submit.
        [HarmonyPostfix, HarmonyPatch(typeof(BaseInput), "GetButtonDown")]
        internal static void FilterSubmit(string buttonName, ref bool __result)
        {
            if (__result && buttonName == "Submit" && BedsideOwnsSpace && Input.GetKeyDown(KeyCode.Space))
                __result = false;
        }
    }
}
