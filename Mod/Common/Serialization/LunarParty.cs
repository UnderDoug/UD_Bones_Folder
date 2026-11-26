using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using UD_Bones_Folder.Mod.Serialization;

using XRL;
using XRL.World;

namespace UD_Bones_Folder.Mod
{
    public class LunarParty : BasePooled<LunarParty>
    {
        #region Pooled Getters

        public static LunarParty Get(LunarPartyIDs CachedLunarPartyIDs)
        {
            if (!CachedLunarPartyIDs.TryPullCachedLunarParty(out var lunarRegent, out var lunarCourtiers))
                throw new ArgumentException("LunarRegent was not found in cache", nameof(CachedLunarPartyIDs));

            return Get(lunarRegent, lunarCourtiers);
        }

        public static LunarParty Get(GameObject LunarRegent, IEnumerable<GameObject> LunarCourtiers)
        {
            if (LunarRegent == null)
                return null;

            var lunarParty = Get();

            lunarParty.LunarRegent = LunarRegent;
            lunarParty.LunarCourtiers.Clear();
            lunarParty.LunarCourtiers.AddRange(LunarCourtiers.IteratorSafe());

            return lunarParty;
        }

        #endregion

        public GameObject LunarRegent;
        public readonly CoalescibleSet<GameObject> LunarCourtiers = new();

        public LunarParty()
            : base()
        { }

        public static LunarParty UncacheLunarParty(LunarPartyIDs CachedLunarPartyIDs)
            => CachedLunarPartyIDs.TryPullCachedLunarParty(out GameObject lunarRegent, out CoalescibleSet<GameObject> lunarCourtiers)
            ? Get(lunarRegent, lunarCourtiers)
            : null
            ;

        public LunarPartyIDs CacheLunarParty()
            => LunarRegent != null
            ? LunarPartyIDs.Get(
                LunarRegent: The.ZoneManager.CacheObject(LunarRegent, cacheTwiceOk: true, replaceIfAlreadyCached: true),
                LunarCourtiers: !LunarCourtiers.IsNullOrEmpty()
                    ? LunarCourtiers.Aggregate(
                        seed: new StringSet(),
                        func: delegate (StringSet a, GameObject n)
                        {
                            a.Add(The.ZoneManager.CacheObject(n, cacheTwiceOk: true, replaceIfAlreadyCached: true));
                            return a;
                        })
                    : null
                )
            : null
            ;

        public LunarParty SetLunarRegent(GameObject LunarRegent, bool WarnAlreadyAssigned = true)
        {
            if (this.LunarRegent != null
                && this.LunarRegent != LunarRegent
                && WarnAlreadyAssigned)
            {
                Utils.Warn($"Probable error loading {nameof(this.LunarRegent)} {LunarRegent.DebugName}, " +
                    $"{nameof(this.LunarRegent)} already assigned {this.LunarRegent.DebugName}");
            }
            this.LunarRegent = LunarRegent;
            return this;
        }

        public LunarPartyIDs CacheLunarCourtiers()
            => !LunarCourtiers.IsNullOrEmpty()
            ? LunarPartyIDs.Get(
                LunarRegent: null,
                LunarCourtiers: LunarCourtiers.Aggregate(
                    seed: new StringSet(),
                    func: delegate (StringSet a, GameObject n)
                    {
                        a.Add(The.ZoneManager.CacheObject(n, cacheTwiceOk: true, replaceIfAlreadyCached: true));
                        return a;
                    })
                )
            : null
            ;

        public LunarPartyIDs CacheLunarPartyThenDispose()
        {
            var cachedLunarParty = CacheLunarParty();
            Dispose();
            return cachedLunarParty;
        }

        public void Obliterate(
            string Reason = null,
            bool Silent = false,
            string ThirdPersonReason = null
            )
        {
            LunarRegent?.Obliterate(Reason, Silent, ThirdPersonReason);
            foreach (var lunarCourtier in LunarCourtiers)
                lunarCourtier?.Obliterate(Reason, Silent, ThirdPersonReason);
            LunarCourtiers.Clear();
            Dispose();
        }

        public override void OnDispose()
        {
            LunarRegent = null;
            LunarCourtiers.Clear();
        }
    }
}
