using System;
using System.Reflection;
using HarmonyLib;

namespace BetterCollectionManager.Patches
{
    internal static class QualityDeckInputPatches
    {
        public static void Install(HarmonyLib.Harmony harmony)
        {
            foreach (Type type in typeof(QualityDeckInputPatches).GetNestedTypes(BindingFlags.NonPublic))
            {
                try { harmony.PatchAll(type); }
                catch (Exception ex) { DebugLog.Exception("Collection quality patch unavailable: " + type.Name, ex); }
            }
            InstallDeckSlotPatches(harmony);
        }

        private static void InstallDeckSlotPatches(HarmonyLib.Harmony harmony)
        {
            PatchPrefix(harmony, typeof(CollectionDeckSlot).GetProperty("PreferredPremium", BindingFlags.Instance | BindingFlags.Public)?.GetGetMethod(true),
                nameof(SlotPreferredPremiumPrefix), "CollectionDeckSlot.PreferredPremium");
            PatchPrefix(harmony, typeof(CollectionDeckSlot).GetProperty("UnPreferredPremium", BindingFlags.Instance | BindingFlags.Public)?.GetGetMethod(true),
                nameof(SlotUnpreferredPremiumPrefix), "CollectionDeckSlot.UnPreferredPremium");
            PatchPrefix(harmony, typeof(CollectionDeckSlot).GetMethod("GetPreferredPremiumVariant", BindingFlags.Instance | BindingFlags.Public, null,
                new[] { typeof(TAG_PREMIUM).MakeByRefType(), typeof(int).MakeByRefType() }, null),
                nameof(SlotPreferredVariantPrefix), "CollectionDeckSlot.GetPreferredPremiumVariant");
            PatchPrefix(harmony, typeof(CollectionDeckSlot).GetMethod("GetUnpreferredPremiumVariant", BindingFlags.Instance | BindingFlags.Public, null,
                new[] { typeof(TAG_PREMIUM).MakeByRefType(), typeof(int).MakeByRefType() }, null),
                nameof(SlotUnpreferredVariantPrefix), "CollectionDeckSlot.GetUnpreferredPremiumVariant");
            PatchPrefix(harmony, typeof(CollectionDraggableCardVisual).GetMethod("ChangeActor", BindingFlags.Instance | BindingFlags.Public, null,
                new[] { typeof(Actor), typeof(CollectionUtils.ViewMode), typeof(TAG_PREMIUM), typeof(int) }, null),
                nameof(HeldVisualChangeActorPrefix), "CollectionDraggableCardVisual.ChangeActor");
        }

        private static void PatchPrefix(HarmonyLib.Harmony harmony, MethodBase target, string prefixName, string label)
        {
            if (harmony == null || target == null) return;
            try
            {
                MethodInfo prefix = typeof(QualityDeckInputPatches).GetMethod(prefixName, BindingFlags.Static | BindingFlags.NonPublic);
                if (prefix != null) harmony.Patch(target, prefix: new HarmonyMethod(prefix));
            }
            catch (Exception ex) { DebugLog.Exception("Deck slot quality patch unavailable: " + label, ex); }
        }

        private static bool SlotPreferredPremiumPrefix(CollectionDeckSlot __instance, ref TAG_PREMIUM __result)
        {
            try
            {
                if (!QualityDeckInput.TryPickSlotPremiumVariant(__instance, true, out TAG_PREMIUM premium, out _)) return true;
                __result = premium;
                return false;
            }
            catch (Exception ex) { DebugLog.Exception("Deck slot preferred premium selection failed", ex); return true; }
        }

        private static bool SlotUnpreferredPremiumPrefix(CollectionDeckSlot __instance, ref TAG_PREMIUM __result)
        {
            try
            {
                if (!QualityDeckInput.TryPickSlotPremiumVariant(__instance, false, out TAG_PREMIUM premium, out _)) return true;
                __result = premium;
                return false;
            }
            catch (Exception ex) { DebugLog.Exception("Deck slot unpreferred premium selection failed", ex); return true; }
        }

        private static bool SlotPreferredVariantPrefix(CollectionDeckSlot __instance, ref TAG_PREMIUM premium, ref int premiumVariantId)
        {
            try
            {
                if (!QualityDeckInput.TryPickSlotPremiumVariant(__instance, true, out TAG_PREMIUM selected, out int selectedVariant)) return true;
                premium = selected;
                premiumVariantId = selectedVariant;
                return false;
            }
            catch (Exception ex) { DebugLog.Exception("Deck slot preferred variant selection failed", ex); return true; }
        }

        private static bool SlotUnpreferredVariantPrefix(CollectionDeckSlot __instance, ref TAG_PREMIUM premium, ref int premiumVariantId)
        {
            try
            {
                if (!QualityDeckInput.TryPickSlotPremiumVariant(__instance, false, out TAG_PREMIUM selected, out int selectedVariant)) return true;
                premium = selected;
                premiumVariantId = selectedVariant;
                return false;
            }
            catch (Exception ex) { DebugLog.Exception("Deck slot unpreferred variant selection failed", ex); return true; }
        }

        private static void HeldVisualChangeActorPrefix(CollectionDraggableCardVisual __instance, CollectionUtils.ViewMode vtype,
            TAG_PREMIUM premium, ref int premiumVariantId)
        {
            try { QualityDeckInput.AlignHeldSlotVariant(__instance, vtype, premium, ref premiumVariantId); }
            catch (Exception ex) { DebugLog.Exception("Held deck card variant alignment failed", ex); }
        }

        [HarmonyPatch(typeof(CollectionInputMgr), "UpdateHeldCardVisual")]
        private static class HeldReleasePatch
        {
            [HarmonyPrefix]
            public static bool Prefix(CollectionInputMgr __instance)
            {
                try { return !ComboCollectionCards.TryHandleDragRelease(__instance) && !QualityDeckInput.TryHandleRelease(__instance); }
                catch (Exception ex) { DebugLog.Exception("Collection held-card release failed", ex); return false; }
            }
        }

        [HarmonyPatch(typeof(CollectionCardVisual), "OnRelease")]
        private static class ClickPatch
        {
            [HarmonyPrefix, HarmonyPriority(Priority.Low)]
            public static void Prefix(CollectionCardVisual __instance, out QualityAddRequest __state)
            {
                __state = null;
                try { __state = QualityDeckInput.BeginClick(__instance); }
                catch (Exception ex) { DebugLog.Exception("Collection quality click setup failed", ex); }
            }
            [HarmonyFinalizer]
            public static Exception Finalizer(Exception __exception, QualityAddRequest __state)
            { QualityDeckInput.EndClick(__state); return __exception; }
        }

        [HarmonyPatch(typeof(CollectionInputMgr), "GrabCardTile")]
        private static class DeckTileGrabPatch
        {
            [HarmonyPostfix] public static void Postfix(bool __result) { if (__result) QualityDeckInput.ClearDrag(); }
        }

        [HarmonyPatch(typeof(CollectionInputMgr), "GrabCard")]
        private static class OtherGrabPatch
        {
            [HarmonyPostfix] public static void Postfix(bool __result) { if (__result) QualityDeckInput.ClearDrag(); }
        }

        [HarmonyPatch(typeof(CollectionInputMgr), "DropCard")]
        private static class DropPatch
        {
            private static readonly System.Reflection.PropertyInfo s_overDeck = AccessTools.Property(typeof(CollectionInputMgr), "MouseIsOverDeck");
            [HarmonyPrefix]
            public static void Prefix(CollectionInputMgr __instance, ref bool dragCanceled, out QualityAddRequest __state)
            {
                __state = QualityDeckInput.BeginDrop(dragCanceled);
                try
                {
                    bool overDeck = s_overDeck != null && (bool)s_overDeck.GetValue(__instance, null);
                    if (ComboCollectionCards.PrepareComboDrop(dragCanceled, overDeck)) dragCanceled = true;
                    if (QualityDeckInput.PrepareDrop(dragCanceled, overDeck)) dragCanceled = true;
                }
                catch (Exception ex) { DebugLog.Exception("Collection quality drop setup failed", ex); }
            }
            [HarmonyFinalizer]
            public static Exception Finalizer(Exception __exception, QualityAddRequest __state)
            { QualityDeckInput.EndDrop(__state, __exception != null); return __exception; }
        }

        [HarmonyPatch(typeof(CollectionDeckTray), "AddCard", new[] { typeof(EntityDef), typeof(TAG_PREMIUM),
            typeof(int), typeof(bool), typeof(Actor), typeof(DeckRule.RuleType[]) })]
        private static class AddPatch
        {
            [HarmonyPrefix]
            public static bool Prefix(EntityDef cardEntityDef, ref TAG_PREMIUM premium, ref int variantId, bool playSound,
                ref Actor animateActor, DeckRule.RuleType[] ignoreRules, ref bool __result)
            {
                try { return QualityDeckInput.RouteAdd(cardEntityDef, ref premium, ref variantId, playSound, ref animateActor, ignoreRules, ref __result); }
                catch (Exception ex) { DebugLog.Exception("Collection quality add selection failed", ex); return true; }
            }
        }

        [HarmonyPatch(typeof(CollectionCardVisual), "ShowLock", new[] { typeof(CollectionCardVisual.LockType),
            typeof(string), typeof(bool), typeof(CollectionDeck) })]
        private static class LockPatch
        {
            [HarmonyPrefix]
            public static void Prefix(CollectionCardVisual __instance, ref CollectionCardVisual.LockType lockType, ref string reason)
            {
                try { if (!ComboCollectionCards.TryAdjustComboLock(__instance, ref lockType, ref reason)) QualityDeckInput.AdjustLock(__instance, ref lockType, ref reason); }
                catch (Exception ex) { DebugLog.Exception("Collection quality lock adjustment failed", ex); }
            }
        }
    }
}
