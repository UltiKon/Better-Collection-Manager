using System;
using System.Collections.Generic;

namespace BetterCollectionManager
{
    internal enum DisenchantMode { All, KeepPlayset, One }

    internal sealed class DisenchantVariant
    {
        internal string CardId;
        internal string SetName;
        internal int VariantId;
        internal bool IsInspected = true;
        internal TAG_PREMIUM Premium;
        internal int Owned, SellValue;
        internal bool CanDisenchant;
    }

    internal sealed class DisenchantRemoval
    {
        internal string CardId;
        internal string SetName;
        internal int VariantId;
        internal bool IsInspected;
        internal TAG_PREMIUM Premium;
        internal int Count, SellValue;
    }

    /// <summary>Variants are ordered from highest to lowest preference. Trial copies never enter this list.</summary>
    internal sealed class DisenchantPlan
    {
        internal readonly List<DisenchantRemoval> Removals = new List<DisenchantRemoval>();
        internal readonly Dictionary<TAG_PREMIUM, int> Counts = new Dictionary<TAG_PREMIUM, int>();
        internal int Count, Dust;

        internal bool IncludesReprints => Removals.Exists(entry => !entry.IsInspected);

        internal bool SameRemovals(DisenchantPlan other)
        {
            if (Removals.Count != other.Removals.Count) return false;
            for (int i = 0; i < Removals.Count; i++)
            {
                DisenchantRemoval left = Removals[i];
                bool matched = false;
                for (int j = 0; j < other.Removals.Count; j++)
                {
                    DisenchantRemoval right = other.Removals[j];
                    if (left.CardId == right.CardId && left.VariantId == right.VariantId
                        && left.Premium == right.Premium && left.Count == right.Count)
                    {
                        matched = true;
                        break;
                    }
                }
                if (!matched) return false;
            }
            return true;
        }

        internal static DisenchantPlan Create(IReadOnlyList<DisenchantVariant> variants, DisenchantMode mode, TAG_PREMIUM selected, int keepCount = 2)
        {
            var plan = new DisenchantPlan();
            int keep = mode == DisenchantMode.KeepPlayset ? Math.Max(0, keepCount) : 0;
            foreach (var variant in variants)
            {
                int owned = Math.Max(0, variant.Owned);
                int retained = Math.Min(keep, owned);
                keep -= retained;
                int count = mode == DisenchantMode.One
                    ? (variant.IsInspected && variant.Premium == selected ? Math.Min(1, owned) : 0)
                    : owned - retained;
                if (!variant.CanDisenchant || count == 0) continue;
                plan.Removals.Add(new DisenchantRemoval
                {
                    CardId = variant.CardId,
                    SetName = variant.SetName,
                    VariantId = variant.VariantId,
                    IsInspected = variant.IsInspected,
                    Premium = variant.Premium,
                    Count = count,
                    SellValue = variant.SellValue
                });
                plan.Counts[variant.Premium] = (plan.Counts.TryGetValue(variant.Premium, out int existing) ? existing : 0) + count;
                plan.Count = checked(plan.Count + count);
                plan.Dust = checked(plan.Dust + count * variant.SellValue);
            }
            return plan;
        }
    }
}
