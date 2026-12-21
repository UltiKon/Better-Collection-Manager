using System;
using System.Linq;
using System.Reflection;
using BetterCollectionManager;
using BetterCollectionManager.Patches;
using UnityEngine;

// Attribute doubles let the fixtures execute the actual production hook bodies.
// Native game integration remains a separate in-game check.
namespace HarmonyLib
{
    public sealed class Harmony
    {
        public void PatchAll(Type type) { }
        public readonly System.Collections.Generic.List<MethodBase> Patched = new System.Collections.Generic.List<MethodBase>();
        public readonly System.Collections.Generic.Dictionary<MethodBase, (HarmonyMethod Prefix, HarmonyMethod Finalizer)> Hooks = new System.Collections.Generic.Dictionary<MethodBase, (HarmonyMethod, HarmonyMethod)>();
        public void Patch(MethodBase method, HarmonyMethod prefix = null, HarmonyMethod finalizer = null, HarmonyMethod postfix = null)
        { Patched.Add(method); Hooks[method] = (prefix, finalizer); }
    }
    public sealed class HarmonyMethod { public int priority; public readonly MethodInfo Method; public HarmonyMethod(MethodInfo method) { Method = method; } }
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch(Type type, string method) { }
        public HarmonyPatch(Type type, string method, Type[] arguments) { }
    }
    public sealed class HarmonyPrefix : Attribute { }
    public sealed class HarmonyPostfix : Attribute { }
    public sealed class HarmonyFinalizer : Attribute { }
    public sealed class HarmonyPriority : Attribute { public HarmonyPriority(int priority) { } }
    public static class Priority { public const int Low = 200, First = 800; }
    public static class AccessTools
    {
        public delegate ref TValue FieldRef<T, TValue>(T instance);
        private static class Slot<T, TValue> { public static TValue Value; }
        public static FieldRef<T, TValue> FieldRefAccess<T, TValue>(string name)
        {
            var field = Field(typeof(T), name) ?? throw new MissingFieldException(name);
            return (T instance) => { Slot<T, TValue>.Value = (TValue)field.GetValue(instance); return ref Slot<T, TValue>.Value; };
        }
        public static Type TypeByName(string name) => AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType(name)).FirstOrDefault(type => type != null);
        public static MethodInfo Method(Type type, string name) => type.GetMethod(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        public static FieldInfo Field(Type type, string name) => type.GetField(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        public static MethodInfo PropertyGetter(Type type, string name) => Property(type, name)?.GetGetMethod(true);
        public static PropertyInfo Property(Type type, string name) => type.GetProperty(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    }
}

internal static partial class Program
{
    private static object InvokeQualityHook(string type, string method, params object[] args) =>
        typeof(QualityDeckInputPatches).GetNestedType(type, BindingFlags.NonPublic)
            .GetMethod(method, BindingFlags.Static | BindingFlags.Public).Invoke(null, args);

    private static void CheckDragHooks()
    {
        foreach (ClickQualityMode clickMode in Enum.GetValues(typeof(ClickQualityMode)))
        foreach (DragQualityMode mode in Enum.GetValues(typeof(DragQualityMode)))
        {
            bool split = clickMode == ClickQualityMode.ClickedHalf || mode == DragQualityMode.DraggedHalf;
            var fixture = QualityCase(split ? -1 : 1, split ? 1 : 2, 2,
                split ? QualityDisplayMode.Split : QualityDisplayMode.HighestOnly);
            CollectionQualitySettings.Click = clickMode;
            CollectionQualitySettings.Drag = mode;
            fixture.Actor.Premium = mode == DragQualityMode.DraggedHalf ? TAG_PREMIUM.NORMAL : TAG_PREMIUM.GOLDEN;
            var input = CollectionInputMgr.Get();
            // Only the real native pickup event runs: there is no GrabCardVisual
            // or AddCard Harmony hook in this integration fixture.
            fixture.Visual.Shown = false;
            input.NativeGrab(fixture.Visual);
            input.OverDeck = true;
            Input.LeftReleased = true;
            bool runNative = (bool)InvokeQualityHook("HeldReleasePatch", "Prefix", input);
            Check(!runNative && input.DropCalls == 1 && input.LastDropCanceled && !input.HasHeldCard(),
                "Release must cancel the native drag before the original held-card update can insert anything");
            Check(fixture.Tray.Added.Count == 0, "The mouse release itself must not insert a quality before native cleanup");
            Time.frameCount++;
            QualityDeckInput.OnUpdate();
            if (mode == DragQualityMode.ChooseOnDrop)
            {
                Check(fixture.Tray.Added.Count == 0 && ButtonListMenu.Visible is QualityChoiceMenu,
                    "Release in chooser mode must display variants without adding a card");
                ButtonListMenu.Visible.Buttons.First(b => b.m_ButtonText.Text.StartsWith("Normal")).Click();
            }
            TAG_PREMIUM expected = mode == DragQualityMode.ChooseOnDrop || mode == DragQualityMode.DraggedHalf ? TAG_PREMIUM.NORMAL
                : clickMode == ClickQualityMode.PreferredOrder ? TAG_PREMIUM.SIGNATURE : TAG_PREMIUM.GOLDEN;
            Check(fixture.Tray.Added.SequenceEqual(new[] { expected }),
                "Release must honor the selected variant or automatic drag priority");
            QualityDeckInput.OnUpdate();
            Check(input.DropCalls == 1 && fixture.Tray.Added.Count == 1,
                "A second observer of the same release must not cancel or insert twice");
            Check(fixture.Tray.Suggestions == 1 && !UniversalInputManager.Get().DialogActive,
                "Release routing must finalize once and leave the collection interactive");
        }

        var fallback = QualityCase(1, 1, 1);
        CollectionQualitySettings.Drag = DragQualityMode.ChooseOnDrop;
        var current = CollectionInputMgr.Get();
        current.NativeGrab(fallback.Visual);
        current.OverDeck = true;
        Input.LeftReleased = true;
        QualityDeckInput.OnUpdate(); // No Harmony release or drop hook runs.
        Check(current.DropCalls == 1 && current.LastDropCanceled && fallback.Tray.Added.Count == 0,
            "The mod update must intercept release independently of Harmony pickup/drop hooks");
        Time.frameCount++;
        QualityDeckInput.OnUpdate();
        Check(ButtonListMenu.Visible is QualityChoiceMenu && fallback.Tray.Added.Count == 0,
            "The independent release observer must open the quality selector");
        Check(QualityDeckInput.CancelChoice() && fallback.Tray.Added.Count == 0 && !UniversalInputManager.Get().DialogActive,
            "Canceling the release selector must add nothing and restore native input");

        foreach (bool deckTile in new[] { false, true })
        {
            var outside = QualityCase(1, 1, 1);
            current = CollectionInputMgr.Get();
            current.NativeGrab(outside.Visual);
            current.OverDeck = deckTile;
            if (deckTile) current.Held.Slot = new CollectionDeckSlot();
            Input.LeftReleased = true;
            Check((bool)InvokeQualityHook("HeldReleasePatch", "Prefix", current) && current.DropCalls == 0,
                "Drops outside the deck and dragging an existing deck slot must retain native handling");
            QualityDeckInput.ClearDrag();
        }
        var stale = QualityCase(1, 1, 1);
        current = CollectionInputMgr.Get();
        current.NativeGrab(stale.Visual);
        current.OverDeck = true;
        stale.Manager.EditedDeck = new CollectionDeck();
        Input.LeftReleased = true;
        Check(!(bool)InvokeQualityHook("HeldReleasePatch", "Prefix", current) && current.LastDropCanceled,
            "A release after changing deck must cancel the old drag rather than inserting into another deck");
        Time.frameCount++;
        QualityDeckInput.OnUpdate();
        Check(stale.Tray.Added.Count == 0 && ButtonListMenu.Visible == null,
            "A canceled stale drag must never open a selector or insert later");
        Input.LeftReleased = false;
        CheckDeckSlotQualityHooks();
    }

    private static void CheckDeckSlotQualityHooks()
    {
        TAG_PREMIUM[] savedOrder = (TAG_PREMIUM[])PreferredPremiumPrefs.Order.Clone();
        try
        {
            PreferredPremiumPrefs.Order = new[] { TAG_PREMIUM.DIAMOND, TAG_PREMIUM.SIGNATURE, TAG_PREMIUM.GOLDEN, TAG_PREMIUM.NORMAL };
            var harmony = new HarmonyLib.Harmony();
            QualityDeckInputPatches.Install(harmony);
            Check(harmony.Patched.Count == 5, "QualityDeckInputPatches.Install must patch all 5 deck slot quality hooks");

            // Golden added first, then Normal: must keep Golden and remove Normal first.
            var goldThenNormal = new CollectionDeckSlot();
            goldThenNormal.AddCard(1, TAG_PREMIUM.GOLDEN, 0);
            goldThenNormal.AddCard(1, TAG_PREMIUM.NORMAL, 0);
            Check(QualityDeckInput.TryPickSlotPremiumVariant(goldThenNormal, true, out TAG_PREMIUM pref, out int prefVar)
                && pref == TAG_PREMIUM.GOLDEN && prefVar == 0,
                "Slot with Golden then Normal must display Golden as preferred");
            Check(QualityDeckInput.TryPickSlotPremiumVariant(goldThenNormal, false, out TAG_PREMIUM unpref, out int unprefVar)
                && unpref == TAG_PREMIUM.NORMAL && unprefVar == 0,
                "Slot with Golden then Normal must remove Normal before Golden");

            // Normal added first, then Golden: insertion order must not invert either choice.
            var normalThenGold = new CollectionDeckSlot();
            normalThenGold.AddCard(1, TAG_PREMIUM.NORMAL, 0);
            normalThenGold.AddCard(1, TAG_PREMIUM.GOLDEN, 0);
            Check(QualityDeckInput.TryPickSlotPremiumVariant(normalThenGold, true, out pref, out prefVar)
                && pref == TAG_PREMIUM.GOLDEN && prefVar == 0,
                "Slot with Normal then Golden must still display Golden as preferred");
            Check(QualityDeckInput.TryPickSlotPremiumVariant(normalThenGold, false, out unpref, out unprefVar)
                && unpref == TAG_PREMIUM.NORMAL && unprefVar == 0,
                "Slot with Normal then Golden must still remove Normal first");

            // Signature + Golden: remove Golden first, keep Signature.
            var sigAndGold = new CollectionDeckSlot();
            sigAndGold.AddCard(1, TAG_PREMIUM.SIGNATURE, 0);
            sigAndGold.AddCard(1, TAG_PREMIUM.GOLDEN, 0);
            Check(QualityDeckInput.TryPickSlotPremiumVariant(sigAndGold, false, out unpref, out _)
                && unpref == TAG_PREMIUM.GOLDEN,
                "Slot with Signature and Golden must remove Golden before Signature");

            // Diamond + Signature respects user quality priority order.
            var diaAndSig = new CollectionDeckSlot();
            diaAndSig.AddCard(1, TAG_PREMIUM.DIAMOND, 0);
            diaAndSig.AddCard(1, TAG_PREMIUM.SIGNATURE, 0);
            Check(QualityDeckInput.TryPickSlotPremiumVariant(diaAndSig, true, out pref, out _) && pref == TAG_PREMIUM.DIAMOND
                && QualityDeckInput.TryPickSlotPremiumVariant(diaAndSig, false, out unpref, out _) && unpref == TAG_PREMIUM.SIGNATURE,
                "Default order Diamond > Signature must remove Signature before Diamond");

            PreferredPremiumPrefs.SetPriority(0, TAG_PREMIUM.SIGNATURE);
            Check(QualityDeckInput.TryPickSlotPremiumVariant(diaAndSig, true, out pref, out _) && pref == TAG_PREMIUM.SIGNATURE
                && QualityDeckInput.TryPickSlotPremiumVariant(diaAndSig, false, out unpref, out _) && unpref == TAG_PREMIUM.DIAMOND,
                "Custom order Signature > Diamond must remove Diamond before Signature");
            PreferredPremiumPrefs.Order = new[] { TAG_PREMIUM.DIAMOND, TAG_PREMIUM.SIGNATURE, TAG_PREMIUM.GOLDEN, TAG_PREMIUM.NORMAL };

            // Zeroed dictionary entries after removal must be skipped.
            var afterRemove = new CollectionDeckSlot();
            afterRemove.SetCount(0, TAG_PREMIUM.NORMAL, 0);
            afterRemove.AddCard(1, TAG_PREMIUM.GOLDEN, 0);
            Check(QualityDeckInput.TryPickSlotPremiumVariant(afterRemove, false, out unpref, out _) && unpref == TAG_PREMIUM.GOLDEN,
                "Zeroed-out dictionary entries must be ignored when choosing remaining quality");

            // Empty slot must fall through to native fallback.
            var emptySlot = new CollectionDeckSlot();
            Check(!QualityDeckInput.TryPickSlotPremiumVariant(emptySlot, false, out _, out _),
                "Empty deck slot must return false so native fallback runs");

            // Two Signature variants: preferred keeps higher VariantID, unpreferred removes lower VariantID.
            var twoVariants = new CollectionDeckSlot();
            twoVariants.AddCard(1, TAG_PREMIUM.SIGNATURE, 1);
            twoVariants.AddCard(1, TAG_PREMIUM.SIGNATURE, 0);
            Check(QualityDeckInput.TryPickSlotPremiumVariant(twoVariants, true, out pref, out prefVar)
                && pref == TAG_PREMIUM.SIGNATURE && prefVar == 1
                && QualityDeckInput.TryPickSlotPremiumVariant(twoVariants, false, out unpref, out unprefVar)
                && unpref == TAG_PREMIUM.SIGNATURE && unprefVar == 0,
                "Same-quality alternate variants must keep higher VariantID and remove lower VariantID first");

            // Dragging a deck slot mixing alternate Signature variantId=1 with Normal variantId=0 must align held variantId to 0.
            var mixedVariantSlot = new CollectionDeckSlot();
            mixedVariantSlot.AddCard(1, TAG_PREMIUM.SIGNATURE, 1);
            mixedVariantSlot.AddCard(1, TAG_PREMIUM.NORMAL, 0);
            var held = new CollectionDraggableCardVisual { Slot = mixedVariantSlot };
            int dragVariant = 1;
            QualityDeckInput.AlignHeldSlotVariant(held, CollectionUtils.ViewMode.CARDS, TAG_PREMIUM.NORMAL, ref dragVariant);
            Check(dragVariant == 0, "Dragging unpreferred Normal out of a mixed-variant slot must align VariantID to Normal's 0");

            int nonSlotVariant = 2;
            QualityDeckInput.AlignHeldSlotVariant(new CollectionDraggableCardVisual { Slot = null }, CollectionUtils.ViewMode.CARDS, TAG_PREMIUM.SIGNATURE, ref nonSlotVariant);
            Check(nonSlotVariant == 2, "Collection drags without a deck slot must keep their original VariantID");

            // Invoke Harmony prefix helpers directly to verify out/ref propagation.
            MethodInfo unprefVarPrefix = typeof(QualityDeckInputPatches).GetMethod("SlotUnpreferredVariantPrefix", BindingFlags.Static | BindingFlags.NonPublic);
            object[] unprefArgs = { goldThenNormal, TAG_PREMIUM.GOLDEN, 9 };
            bool runOriginal = (bool)unprefVarPrefix.Invoke(null, unprefArgs);
            Check(!runOriginal && (TAG_PREMIUM)unprefArgs[1] == TAG_PREMIUM.NORMAL && (int)unprefArgs[2] == 0,
                "SlotUnpreferredVariantPrefix must short-circuit with Normal variant 0");

            MethodInfo prefPropPrefix = typeof(QualityDeckInputPatches).GetMethod("SlotPreferredPremiumPrefix", BindingFlags.Static | BindingFlags.NonPublic);
            object[] prefPropArgs = { normalThenGold, TAG_PREMIUM.NORMAL };
            runOriginal = (bool)prefPropPrefix.Invoke(null, prefPropArgs);
            Check(!runOriginal && (TAG_PREMIUM)prefPropArgs[1] == TAG_PREMIUM.GOLDEN,
                "SlotPreferredPremiumPrefix must short-circuit with Golden");

            MethodInfo unprefPropPrefix = typeof(QualityDeckInputPatches).GetMethod("SlotUnpreferredPremiumPrefix", BindingFlags.Static | BindingFlags.NonPublic);
            object[] unprefPropArgs = { goldThenNormal, TAG_PREMIUM.GOLDEN };
            runOriginal = (bool)unprefPropPrefix.Invoke(null, unprefPropArgs);
            Check(!runOriginal && (TAG_PREMIUM)unprefPropArgs[1] == TAG_PREMIUM.NORMAL,
                "SlotUnpreferredPremiumPrefix must short-circuit with Normal");
        }
        finally
        {
            PreferredPremiumPrefs.Order = savedOrder;
        }
    }
}
