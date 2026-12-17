using HarmonyLib;

namespace ProbablyStolenDoctor.Host
{
    [HarmonyPatch]
    internal static class DoctorItemDisplay
    {
        private const string PillName = "Birth Control Pill", PillNameZh = "避孕药", PillNameJa = "避妊薬";
        private const string PillFlavor = "A contraceptive pill that prevents pregnancy. It's a combination of estrogen and progestin hormones.";
        private const string PillFlavorZh = "用于防止怀孕的避孕药。它是雌激素和孕激素的结合体。";
        private const string PillFlavorJa = "妊娠を防ぐ避妊用の薬。エストロゲンとプロゲスチンのホルモンが配合されている。";
        private const string HubLegacyDescription = "Fit this hub in the rack and insert a charged Energy Cell. It supplies the other fitted machines.";
        private const string HubLegacyDescriptionZh = "装到器材架上，再插入有电的能量电池。总站会为同架的其他设备供电。";
        private const string HubSingleSlotDescription = "Fit the hub in the rack. Insert a charged Energy Cell or an active Current Converter to power the other fitted machines.";
        private const string HubSingleSlotDescriptionZh = "把总站装到器材架上。插入有电的能量电池，或装上已打开的电流转换器，就能给同架的其他设备供电。";

        private static bool HasDefinition(GameItem item,out (string name,string description) definition)
        {
            definition = default;
            if (item.spriteAtlasPath == DoctorMod.ModId && DoctorItemDefinitions.TryGet(item.identifier,out definition))
                return true;
            // Native papers use shared artwork. Their factory stamps the issuing mod
            // and registers the stable item ID separately from the saved display text.
            if (!item.IsTag("GUIDE_PAPER_TAG") || !item.IsTag("MOD_ID_TAG") ||
                item.GetTagReadonly("MOD_ID_TAG").GetString() != DoctorMod.ModId) return false;
            foreach (var entry in PaperBookRegistry.OfMod(DoctorMod.ModId))
            {
                var paper = entry.data?.item;
                if (paper == null || string.IsNullOrEmpty(item.identifier) ||
                    entry.registeredItemId != item.identifier || paper.id != item.identifier) continue;
                definition = (paper.name,paper.description);
                return true;
            }
            return false;
        }

        private static bool IsNativePill(GameItem item) => item.identifier == "birth_control_pill" &&
            item.spriteAtlasPath == "Items/items_medical" && item.spritePath == "items_medical_15";

        // The game owns the Korean wording. Remember only actual Item-table defaults,
        // separately for each field. Never infer a default from the alphabet of a save.
        private static readonly System.Collections.Generic.HashSet<(string,string)> KoreanDefaults = new();
        private static string NativeDefault(string saved,string english,string chinese,string japanese,string key)
        {
            string current = LocHelper.GetLocalizedItem(key);
            if (string.IsNullOrWhiteSpace(current) || current.Contains(key)) return saved;
            bool nativeKorean = Texts.Korean && Texts.NativeKorean;
            if (nativeKorean) KoreanDefaults.Add((key,current));
            if (saved != english && saved != chinese && saved != japanese &&
                !KoreanDefaults.Contains((key,saved))) return saved;
            return nativeKorean || current == english || current == chinese || current == japanese ? current : saved;
        }

        // Rack windows, medicine quotes and item tooltips use this display name.
        [HarmonyPostfix, HarmonyPatch(typeof(GameItem), nameof(GameItem.GetDisplayName))]
        internal static void LocalizeName(GameItem __instance,bool __0,ref string __result)
        {
            if (__result != __instance.name || __0 && GeneralHelper.HasCustomName(__instance)) return;
            if (HasDefinition(__instance,out var definition))
                __result = Texts.ItemDefault(__result,definition.name);
            else if (IsNativePill(__instance))
                __result = NativeDefault(__result,PillName,PillNameZh,PillNameJa,"item_birth_control_pill_name");
        }

        // The inventory tooltip reads the raw description. Scope the substitution
        // to that read so the save encoder retains the original fields.
        [HarmonyPrefix, HarmonyPatch(typeof(GameItemElement), "GetTooltipBasic")]
        internal static void StartTooltip(GameItemElement __instance,out (string saved,string shown,bool flavor) __state)
        {
            __state = default;
            if (IsNativePill(__instance))
            {
                string savedFlavor = __instance.flavorText;
                string shownFlavor = NativeDefault(savedFlavor,PillFlavor,PillFlavorZh,PillFlavorJa,"item_birth_control_pill_flavor");
                if (shownFlavor == savedFlavor) return;
                __state = (savedFlavor,shownFlavor,true);
                __instance.flavorText = shownFlavor;
                return;
            }
            if (!HasDefinition(__instance,out var definition)) return;
            string saved = __instance.shortDescription;
            string shown = __instance.identifier == DoctorKit.PowerHub &&
                (saved is HubLegacyDescription or HubLegacyDescriptionZh or HubSingleSlotDescription or HubSingleSlotDescriptionZh) ?
                Texts.T(definition.description) :
                Texts.ItemDefault(saved,definition.description);
            if (shown == saved) return;
            __state = (saved,shown,false);
            __instance.shortDescription = shown;
        }

        [HarmonyFinalizer, HarmonyPatch(typeof(GameItemElement), "GetTooltipBasic")]
        internal static void FinishTooltip(GameItemElement __instance,(string saved,string shown,bool flavor) __state)
        {
            if (__state.shown == null) return;
            if (__state.flavor && __instance.flavorText == __state.shown)
                __instance.flavorText = __state.saved;
            else if (!__state.flavor && __instance.shortDescription == __state.shown)
                __instance.shortDescription = __state.saved;
        }
    }
}
