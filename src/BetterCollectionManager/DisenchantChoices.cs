using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace BetterCollectionManager
{
    /// <summary>Choose amounts before entering native single-card warnings or staging a native batch.</summary>
    internal static class DisenchantChoices
    {
        private static bool s_installed, s_nativeRelease;
        private static MethodInfo s_release;
        private static readonly FieldInfo s_pendingServerField = AccessTools.Field(typeof(CraftingManager), "m_pendingServerTransaction");
        private static readonly Queue<ReprintBatch> s_reprintQueue = new Queue<ReprintBatch>();
        private static ReprintBatch s_inFlightReprint;
        private static float s_inFlightDeadline;
        private const float InFlightTimeoutSeconds = 15f;

        internal static bool HasPendingBatch => s_inFlightReprint != null || s_reprintQueue.Count > 0;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            if (s_installed) return;
            try
            {
                s_release = AccessTools.Method(typeof(DisenchantButton), "OnRelease");
                if (s_release == null) throw new MissingMethodException("DisenchantButton.OnRelease");
                harmony.Patch(s_release, prefix: new HarmonyMethod(typeof(DisenchantChoices).GetMethod(nameof(ReleasePrefix), BindingFlags.NonPublic | BindingFlags.Static)));
                MethodInfo execute = AccessTools.Method(typeof(CraftingManager), "DisenchantButtonPressed");
                if (execute == null) throw new MissingMethodException("CraftingManager.DisenchantButtonPressed");
                harmony.Patch(execute, prefix: new HarmonyMethod(typeof(DisenchantChoices).GetMethod(nameof(NativeDisenchantPrefix), BindingFlags.NonPublic | BindingFlags.Static)));
                s_installed = true;
            }
            catch (Exception ex) { DebugLog.Exception("Disenchant choices unavailable", ex); }
        }

        internal static void CancelPendingReprints()
        {
            s_reprintQueue.Clear();
            s_inFlightReprint = null;
            s_inFlightDeadline = 0f;
        }

        internal static void OnCardSaleResult(Network.CardSaleResult result)
        {
            if (result == null) return;
            if (result.Action != Network.CardSaleResult.SaleResult.CARD_WAS_SOLD)
            {
                if (HasPendingBatch)
                {
                    DebugLog.Warning("Aborting remaining reprint disenchants after server result: " + result.Action);
                    CancelPendingReprints();
                }
                return;
            }
            if (s_inFlightReprint != null
                && (string.IsNullOrEmpty(result.AssetName) || result.AssetName == s_inFlightReprint.CardId))
            {
                s_inFlightReprint = null;
                s_inFlightDeadline = 0f;
            }
        }

        internal static void OnUpdate()
        {
            if (!HasPendingBatch) return;
            try { PumpReprintQueue(); }
            catch (Exception ex)
            {
                DebugLog.Exception("Reprint disenchant batch failed; aborting remaining editions", ex);
                CancelPendingReprints();
            }
        }

        internal static void PumpReprintQueue()
        {
            if (!HasPendingBatch) return;
            if (!CollectionQualitySettings.DisenchantPopup || !PreferredQualityMode.IsEnabled || !Network.IsLoggedIn())
            {
                CancelPendingReprints();
                return;
            }
            if (s_inFlightReprint != null)
            {
                if (s_inFlightDeadline > 0f && Time.unscaledTime >= s_inFlightDeadline)
                {
                    DebugLog.Warning("Reprint disenchant timed out waiting for server response; aborting remaining editions");
                    CancelPendingReprints();
                }
                return;
            }
            CraftingManager manager = CraftingManager.Get();
            CollectionManager collection = CollectionManager.Get();
            if (manager == null || collection == null)
            {
                CancelPendingReprints();
                return;
            }
            if (manager.GetPendingServerTransaction() != null || manager.IsCancelling()) return;
            if (manager.IsCardShowing())
            {
                CancelPendingReprints();
                return;
            }
            ReprintBatch batch = s_reprintQueue.Dequeue();
            if (!batch.TrySend(manager, collection))
            {
                CancelPendingReprints();
                return;
            }
            s_inFlightReprint = batch;
            s_inFlightDeadline = Time.unscaledTime + InFlightTimeoutSeconds;
        }

        private static bool IsProtected(TAG_PREMIUM premium)
            => CollectionQualitySettings.NeverDustSignaturesDiamonds && (premium == TAG_PREMIUM.SIGNATURE || premium == TAG_PREMIUM.DIAMOND);

        private static bool IsTemporaryCoreEdition(CollectibleCard card, bool isInspected)
        {
            if (isInspected || card == null || card.IsCraftable) return false;
            return card.Set == TAG_CARD_SET.CORE
                || string.Equals(card.Set.ToString(), "CORE_HIDDEN", StringComparison.Ordinal);
        }

        private static string CanonicalCardId(string cardId)
        {
            if (string.IsNullOrEmpty(cardId)) return cardId;
            if (!GameUtils.IsClassicCard(cardId)) return cardId;
            string legacy = GameUtils.GetLegacyCounterpartCardId(cardId);
            return string.IsNullOrEmpty(legacy) ? cardId : legacy;
        }

        private static string FormatSetName(CollectibleCard card)
        {
            if (card == null) return "";
            try
            {
                string name = GameStrings.GetCardSetName(card.Set);
                if (!string.IsNullOrEmpty(name)) return name;
            }
            catch { }
            return card.Set.ToString();
        }

        private static CraftingPendingTransaction.Operation DisenchantOperation(TAG_PREMIUM premium)
        {
            switch (premium)
            {
                case TAG_PREMIUM.NORMAL: return CraftingPendingTransaction.Operation.NormalDisenchant;
                case TAG_PREMIUM.GOLDEN: return CraftingPendingTransaction.Operation.GoldenDisenchant;
                case TAG_PREMIUM.DIAMOND: return CraftingPendingTransaction.Operation.DiamondDisenchant;
                case TAG_PREMIUM.SIGNATURE: return CraftingPendingTransaction.Operation.SignatureDisenchant;
                default: throw new InvalidOperationException("Unsupported disenchant quality");
            }
        }

        private static bool NativeDisenchantPrefix(CraftingManager __instance)
        {
            if (!CollectionQualitySettings.DisenchantPopup || !CollectionQualitySettings.NeverDustSignaturesDiamonds) return true;
            // Undoing a just-crafted/upgraded copy is a reversal, not a sale.
            if (__instance.GetPendingClientTransaction()?.GetLastTransactionWasCrafting() == true) return true;
            return __instance.GetShownCardInfo(out var _, out var premium, out _) && !IsProtected(premium);
        }

        private static bool ReleasePrefix(DisenchantButton __instance)
        {
            if (!CollectionQualitySettings.DisenchantPopup || s_nativeRelease || !PreferredQualityMode.IsEnabled || !Network.IsLoggedIn()) return true;
            try
            {
                CraftingManager manager = CraftingManager.Get();
                CraftingPendingTransaction transaction = manager.GetPendingClientTransaction();
                // Native Undo must keep its meaning after creating or upgrading a card.
                if (transaction == null || transaction.GetLastTransactionWasCrafting()) return true;
                if (!__instance.IsButtonEnabled() || manager.GetPendingServerTransaction() != null || manager.IsCancelling() || HasPendingBatch) return false;
                Request request = Request.Capture(manager, __instance);
                if (request == null) return false;
                DisenchantChoiceMenu.Open(request);
            }
            catch (Exception ex)
            {
                // A failed picker must never turn a click into an unintended sale.
                DebugLog.Exception("Could not open disenchant choices", ex);
            }
            return false;
        }

        private sealed class ReprintBatch
        {
            internal CraftingManager Manager;
            internal CollectionManager Collection;
            internal string CardId;
            internal int VariantId;
            internal int Dust;
            internal int PopupRevision;
            internal bool ProtectPremiums;
            internal readonly List<DisenchantRemoval> Removals = new List<DisenchantRemoval>();
            internal readonly Dictionary<TAG_PREMIUM, int> ExpectedOwned = new Dictionary<TAG_PREMIUM, int>();

            internal bool TrySend(CraftingManager manager, CollectionManager collection)
            {
                if (Removals.Count == 0
                    || !ReferenceEquals(Manager, manager) || !ReferenceEquals(Collection, collection)
                    || PopupRevision != CollectionQualitySettings.DisenchantPopupRevision
                    || ProtectPremiums != CollectionQualitySettings.NeverDustSignaturesDiamonds) return false;

                int normalOwned = collection.GetNumCopiesInCollection(CardId, TAG_PREMIUM.NORMAL, VariantId);
                int goldenOwned = collection.GetNumCopiesInCollection(CardId, TAG_PREMIUM.GOLDEN, VariantId);
                int signatureOwned = collection.GetNumCopiesInCollection(CardId, TAG_PREMIUM.SIGNATURE, VariantId);
                int diamondOwned = collection.GetNumCopiesInCollection(CardId, TAG_PREMIUM.DIAMOND, VariantId);
                if (normalOwned != ExpectedOwned[TAG_PREMIUM.NORMAL]
                    || goldenOwned != ExpectedOwned[TAG_PREMIUM.GOLDEN]
                    || signatureOwned != ExpectedOwned[TAG_PREMIUM.SIGNATURE]
                    || diamondOwned != ExpectedOwned[TAG_PREMIUM.DIAMOND]) return false;

                var tx = new CraftingPendingTransaction
                {
                    CardID = CardId,
                    VariantID = VariantId,
                    Premium = Removals[0].Premium
                };
                int totalDust = 0;
                foreach (DisenchantRemoval removal in Removals)
                {
                    CollectibleCard card = collection.GetCard(CardId, removal.Premium, VariantId);
                    if (card == null || !card.IsCraftable || IsProtected(removal.Premium)) return false;
                    if (!manager.TryGetCardSellValue(CardId, removal.Premium, VariantId, out int sell) || sell != removal.SellValue) return false;
                    int liveOwned = collection.GetNumCopiesInCollection(CardId, removal.Premium, VariantId);
                    if (removal.Count <= 0 || removal.Count > liveOwned) return false;
                    CraftingPendingTransaction.Operation op = DisenchantOperation(removal.Premium);
                    for (int i = 0; i < removal.Count; i++) tx.Add(op);
                    totalDust = checked(totalDust + removal.Count * sell);
                }
                if (totalDust != Dust) return false;
                int expectedCost = tx.GetExpectedTransactionCost(CardId, VariantId);
                if (expectedCost != -Dust) return false;
                s_pendingServerField?.SetValue(manager, tx);
                Network.Get().CraftingTransaction(tx, expectedCost, normalOwned, goldenOwned, signatureOwned, diamondOwned);
                return true;
            }
        }

        internal sealed class Request
        {
            internal CraftingManager Manager;
            internal CollectionManager Collection;
            internal DisenchantButton Button;
            internal CraftingPendingTransaction Transaction;
            internal string CardId, TransactionCardId, CardName;
            internal TAG_PREMIUM Selected;
            internal int SelectedVariantId, TransactionVariantId;
            internal int KeepCount = 2;
            internal bool HasMultipleEditions;
            internal readonly List<DisenchantVariant> Variants = new List<DisenchantVariant>();
            private bool m_protectPremiums;
            private int m_popupRevision;
            private readonly List<int> m_pending = new List<int>();

            private static List<string> CollectEditions(string shownCardId, string transactionCardId)
            {
                var editions = new List<string>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                void AddEdition(string id)
                {
                    string canonical = CanonicalCardId(id);
                    if (!string.IsNullOrEmpty(canonical) && seen.Add(canonical)) editions.Add(canonical);
                }
                AddEdition(transactionCardId);
                foreach (string id in PreferredQualityCollapse.CounterpartEditions(shownCardId)) AddEdition(id);
                if (transactionCardId != shownCardId)
                    foreach (string id in PreferredQualityCollapse.CounterpartEditions(transactionCardId)) AddEdition(id);
                return editions;
            }

            internal static Request Capture(CraftingManager manager, DisenchantButton button)
            {
                if (!CollectionQualitySettings.DisenchantPopup || !manager.IsCardShowing() || !manager.GetShownCardInfo(out var def, out var premium, out int variantId)) return null;
                CollectionManager collection = CollectionManager.Get();
                var request = new Request { Manager = manager, Collection = collection, Button = button,
                    Transaction = manager.GetPendingClientTransaction(), CardId = def.GetCardId(), CardName = def.GetName(),
                    Selected = premium, SelectedVariantId = variantId };
                if (!manager.IsPendingTransactionForCard(request.CardId)) return null;
                request.TransactionCardId = request.Transaction.CardID;
                request.TransactionVariantId = request.Transaction.VariantID;
                request.m_popupRevision = CollectionQualitySettings.DisenchantPopupRevision;
                request.m_protectPremiums = CollectionQualitySettings.NeverDustSignaturesDiamonds;
                bool isLegendary = (TAG_RARITY)def.GetTag(GAME_TAG.RARITY) == TAG_RARITY.LEGENDARY;
                List<string> editions = CollectEditions(request.CardId, request.TransactionCardId);
                var ownedEditions = new HashSet<string>(StringComparer.Ordinal);
                var qualityEntries = new List<DisenchantVariant>();

                foreach (TAG_PREMIUM quality in PreferredPremiumPrefs.Order)
                {
                    qualityEntries.Clear();
                    foreach (string editionId in editions)
                    {
                        bool isInspected = editionId == request.TransactionCardId;
                        string queryCardId = isInspected ? request.CardId : editionId;
                        int queryVariant = isInspected ? request.TransactionVariantId : 0;
                        CollectibleCard card = collection.GetCard(queryCardId, quality, queryVariant);
                        if (card == null && isInspected && queryCardId != editionId)
                            card = collection.GetCard(editionId, quality, queryVariant);
                        if (IsTemporaryCoreEdition(card, isInspected)) continue;
                        if (card != null && card.Rarity == TAG_RARITY.LEGENDARY) isLegendary = true;
                        int owned = isInspected
                            ? manager.GetNumOwnedIncludePending(request.CardId, quality, queryVariant)
                            : collection.GetNumCopiesInCollection(editionId, quality, queryVariant);
                        if (!isInspected && card == null && owned <= 0) continue;
                        bool hasValue = manager.TryGetCardSellValue(queryCardId, quality, queryVariant, out int sell);
                        bool sellable = card != null && card.IsCraftable && hasValue && !IsProtected(quality);
                        if (owned > 0) ownedEditions.Add(editionId);
                        qualityEntries.Add(new DisenchantVariant
                        {
                            CardId = editionId,
                            SetName = FormatSetName(card),
                            VariantId = queryVariant,
                            IsInspected = isInspected,
                            Premium = quality,
                            Owned = owned,
                            SellValue = sell,
                            CanDisenchant = sellable
                        });
                    }
                    // Within the same quality, keep permanent uncraftable/protected
                    // copies first, then the inspected edition, then other reprints.
                    for (int pass = 0; pass < 3; pass++)
                    {
                        foreach (DisenchantVariant entry in qualityEntries)
                        {
                            int bucket = (!entry.CanDisenchant && entry.Owned > 0) ? 0 : entry.IsInspected ? 1 : 2;
                            if (bucket != pass) continue;
                            request.Variants.Add(entry);
                            request.m_pending.Add(entry.IsInspected ? request.Transaction.GetTransactionAmount(quality) : 0);
                        }
                    }
                }
                request.KeepCount = isLegendary ? 1 : 2;
                request.HasMultipleEditions = ownedEditions.Count > 1
                    || (ownedEditions.Count == 1 && !ownedEditions.Contains(request.TransactionCardId));
                return request;
            }

            internal bool IsCurrent()
            {
                if (!CollectionQualitySettings.DisenchantPopup || m_popupRevision != CollectionQualitySettings.DisenchantPopupRevision
                    || !PreferredQualityMode.IsEnabled || !Network.IsLoggedIn() || Manager == null || Button == null
                    || m_protectPremiums != CollectionQualitySettings.NeverDustSignaturesDiamonds || HasPendingBatch
                    || !ReferenceEquals(Manager, CraftingManager.Get()) || !ReferenceEquals(Collection, CollectionManager.Get())
                    || Manager.IsCancelling() || !Manager.IsCardShowing() || Manager.GetPendingServerTransaction() != null
                    || !ReferenceEquals(Transaction, Manager.GetPendingClientTransaction()) || Transaction.CardID != TransactionCardId
                    || Transaction.VariantID != TransactionVariantId
                    || !Manager.GetShownCardInfo(out var def, out var premium, out int variantId) || def.GetCardId() != CardId || premium != Selected || variantId != SelectedVariantId
                    || Transaction.GetLastTransactionWasCrafting()) return false;
                Request current = Capture(Manager, Button);
                if (current == null || current.KeepCount != KeepCount || current.Variants.Count != Variants.Count) return false;
                for (int i = 0; i < Variants.Count; i++)
                {
                    var before = Variants[i]; var after = current.Variants[i];
                    if (before.CardId != after.CardId || before.VariantId != after.VariantId || before.IsInspected != after.IsInspected
                        || before.Premium != after.Premium || before.Owned != after.Owned || before.SellValue != after.SellValue
                        || before.CanDisenchant != after.CanDisenchant || m_pending[i] != current.m_pending[i]) return false;
                }
                return true;
            }

            internal DisenchantPlan Plan(DisenchantMode mode) => DisenchantPlan.Create(Variants, mode, Selected, KeepCount);

            internal List<DisenchantMode> Choices()
            {
                var modes = new List<DisenchantMode>();
                var plans = new List<DisenchantPlan>();
                // Prefer the native single-copy flow whenever another option
                // removes that exact same copy. Amount alone is not enough:
                // equal counts can still remove different qualities or editions.
                foreach (var mode in new[] { DisenchantMode.One, DisenchantMode.All, DisenchantMode.KeepPlayset })
                {
                    DisenchantPlan plan = Plan(mode);
                    if (plan.Count == 0 || plans.Exists(plan.SameRemovals)) continue;
                    modes.Add(mode); plans.Add(plan);
                }
                modes.Sort();
                return modes;
            }

            internal void Choose(DisenchantMode mode)
            {
                if (!IsCurrent()) return;
                DisenchantPlan plan = Plan(mode);
                if (plan.Count == 0) return;
                if (mode == DisenchantMode.One)
                {
                    try { s_nativeRelease = true; s_release.Invoke(Button, null); }
                    finally { s_nativeRelease = false; }
                    return;
                }
                // Confirm the complete cross-quality (and reprint) batch, including its effect on decks.
                bool showSets = HasMultipleEditions || plan.IncludesReprints;
                var lines = new List<string>();
                foreach (DisenchantRemoval removal in plan.Removals)
                {
                    string line = removal.Count + " × " + PreferredPremiumHelper.PremiumName(removal.Premium);
                    if (showSets)
                    {
                        string label = string.IsNullOrEmpty(removal.SetName) ? removal.CardId : removal.SetName;
                        line += " (" + label + ")";
                    }
                    lines.Add(line);
                }
                string copyWord = plan.Count == 1 ? " copy" : " copies";
                DialogManager.Get().ShowPopup(new AlertPopup.PopupInfo
                {
                    m_headerText = "Disenchant " + plan.Count + copyWord + " of this card?",
                    m_text = CardName + "\n\n" + string.Join("\n", lines) + "\n\n+" + plan.Dust + " Arcane Dust\n\nThis may make decks incomplete. The card preview will close.",
                    m_showAlertIcon = true,
                    m_responseDisplay = AlertPopup.ResponseDisplay.CONFIRM_CANCEL,
                    m_responseCallback = (response, data) =>
                    {
                        if (response != AlertPopup.Response.CONFIRM || !IsCurrent()) return;
                        Apply(plan);
                    }
                });
            }

            private void Apply(DisenchantPlan plan)
            {
                if (!Navigation.CanGoBack || HasPendingBatch) return;
                int pushedOps = 0, inspectedDust = 0;
                var reprintMap = new Dictionary<(string, int), ReprintBatch>();
                var reprintOrder = new List<ReprintBatch>();

                foreach (DisenchantRemoval removal in plan.Removals)
                {
                    if (removal.IsInspected)
                    {
                        CraftingPendingTransaction.Operation operation = DisenchantOperation(removal.Premium);
                        for (int i = 0; i < removal.Count; i++)
                        {
                            Transaction.Add(operation);
                            pushedOps++;
                        }
                        inspectedDust = checked(inspectedDust + removal.Count * removal.SellValue);
                    }
                    else
                    {
                        var key = (removal.CardId, removal.VariantId);
                        if (!reprintMap.TryGetValue(key, out ReprintBatch batch))
                        {
                            batch = new ReprintBatch
                            {
                                Manager = Manager,
                                Collection = Collection,
                                CardId = removal.CardId,
                                VariantId = removal.VariantId,
                                PopupRevision = m_popupRevision,
                                ProtectPremiums = m_protectPremiums
                            };
                            foreach (TAG_PREMIUM quality in new[] { TAG_PREMIUM.NORMAL, TAG_PREMIUM.GOLDEN, TAG_PREMIUM.SIGNATURE, TAG_PREMIUM.DIAMOND })
                                batch.ExpectedOwned[quality] = Collection.GetNumCopiesInCollection(removal.CardId, quality, removal.VariantId);
                            reprintMap[key] = batch;
                            reprintOrder.Add(batch);
                        }
                        batch.Removals.Add(removal);
                        batch.Dust = checked(batch.Dust + removal.Count * removal.SellValue);
                    }
                }

                if (pushedOps > 0) Manager.AdjustUnCommitedArcaneDustChanges(inspectedDust);
                // EnterCraftMode pushes a close handler, including the caller's
                // preview callback. Go through it so a later Back cannot close
                // this already-closed preview again and strand native input.
                bool closed = Navigation.GoBack();
                bool craftClosed = closed && (Manager.IsCancelling() || !ReferenceEquals(Manager.GetPendingClientTransaction(), Transaction));
                if (!craftClosed)
                {
                    for (int i = 0; i < pushedOps; i++) Transaction.Undo();
                    if (pushedOps > 0) Manager.AdjustUnCommitedArcaneDustChanges(-inspectedDust);
                    return;
                }
                Options.Get().SetBool(Option.HAS_DISENCHANTED, true);
                foreach (ReprintBatch batch in reprintOrder) s_reprintQueue.Enqueue(batch);
            }
        }
    }
}
