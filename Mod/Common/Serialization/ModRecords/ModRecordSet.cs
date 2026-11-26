using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Platform.IO;

using Newtonsoft.Json;

using UD_Bones_Folder.Mod.BonesSystem;
using UD_Bones_Folder.Mod.Serialization;

using XRL;
using Newtonsoft.Json.Linq;
using UD_Bones_Folder.Mod.Logging;
using System.Buffers;

namespace UD_Bones_Folder.Mod
{
    [JsonObject(MemberSerialization.OptIn)]
    public class ModRecordSet : CoalescibleSet<ModRecord>, IBonesFile<ModRecordSet>, IPooled<ModRecordSet>
    {
        #region Pooled

        [JsonIgnore]
        protected static ConcurrentBag<ModRecordSet> UnusedPool => IPooled<ModRecordSet>.UnusedPool;

        [JsonIgnore]
        protected static readonly ArrayPool<ModRecord> DefaultPool = ArrayPool<ModRecord>.Shared;

        [JsonIgnore]
        protected bool Pooled;

        [JsonIgnore]
        protected virtual ArrayPool<ModRecord> Pool => DefaultPool;

        bool IPooled.Pooled { get => Pooled; set => Pooled = value; }

        public static ModRecordSet Get()
        {
            lock (UnusedPool)
            {
                if (!UnusedPool.TryTake(out var result))
                    result = new() { Pooled = true };

                return result.Reuse();
            }
        }

        protected ModRecordSet Reuse()
        {
            if (Static)
                throw new Exception($"Attempt to reuse static {GetType()?.ToStringWithGenerics()}");

            if (!Pooled)
                throw new Exception($"Attempt to reuse {GetType()?.ToStringWithGenerics()} not in pool");

            Pooled = false;
            Items = Pool.Rent(DefaultCapacity);
            EqualityComparer = ModRecord.EQComp;
            Coalescer = Coalescer<ModRecord>.Default;
            return this;
        }

        public bool CheckDispose()
        {
            if (Static)
                return false;

            OnDispose();
            return true;
        }

        public void OnDispose()
        {
            foreach (var modRecord in this)
                modRecord.Dispose();

            base.Dispose();
        }

        protected override void ClearItems()
        {
            if (Size > 0)
            {
                Array.Clear(Items, 0, Length);
                Pool.Return(ref _Items);
                Length = (Size = 0);
            }
        }

        public override void Dispose()
        {
            if (!CheckDispose())
                return;

            if (!Pooled)
            {
                Pooled = true;
                lock (UnusedPool)
                    UnusedPool.Add(this);
            }
        }

        #region Pooled Getters

        public static ModRecordSet Get(string ID, string BonesModVersion)
        {
            var recordSet = Get();
            recordSet.ID = ID;
            recordSet.BonesModVersion = BonesModVersion;
            return recordSet;
        }

        public static ModRecordSet Get(IEnumerable<ModRecord> ModRecords, bool Static)
        {
            var recordSet = !Static
                ? Get()
                : new() { Static = true }
                ;

            recordSet.EnsureCapacity(ModRecords?.Count() ?? 4);
            foreach (var modRecord in ModRecords.IteratorSafe())
            {
                var newModRecord = modRecord.Clone();
                if (!recordSet.Add(newModRecord))
                    newModRecord.Dispose();
            }
            return recordSet;
        }

        public static ModRecordSet Get(IEnumerable<ModRecord> ModRecords)
            => Get(ModRecords, false)
            ;

        public static ModRecordSet Get(string ID, string BonesModVersion, IEnumerable<ModRecord> ModRecords)
        {
            var recordSet = Get(ID, BonesModVersion);
            recordSet.SetModRecords(ModRecords);
            return recordSet;
        }

        public static ModRecordSet GetEmpty()
            => Get(Guid.Empty.ToString(), Utils.ModVersion.ToString(), RunningMods)
            ;

        public static ModRecordSet GetCurrent()
            => Get(The.Game.GameID, Utils.ModVersion.ToString(), RunningMods)
            ;

        public static ModRecordSet Get(string ID, string BonesModVersion, IEnumerable<string> ModsEnabled)
        {
            var recordSet = Get(ID, BonesModVersion);
            recordSet.SetModRecords(ModsEnabled.IteratorSafe().Select(s => ModRecord.ParseString(s)).Where(r => r != null), Clone: false);
            return recordSet;
        }

        public static ModRecordSet Get(ModRecordSet Source)
            => Get(Source.ID, Source.BonesModVersion, Source)
            ;

        public static ModRecordSet Get(string JSON)
        {
            var modConfig = Get();
            JsonConvert.PopulateObject(JSON, modConfig);
            return modConfig;
        }

        public static async Task<ModRecordSet> GetAsync(string FilePath)
            => await File.ExistsAsync(FilePath)
            ? Get(await File.ReadAllTextAsync(FilePath))
            : null
            ;

        #endregion
        #endregion

        public static readonly ModRecordSet RunningMods = Get(ModRecord.YieldRunningMods(), true);
        public static readonly ModRecordSet AvailableMods = Get(ModRecord.YieldAvailableMods(), true);

        [JsonIgnore]
        string IBonesFile.FileName => BonesManager.ModConfigName;
        [JsonIgnore]
        string IBonesFile.Extension => BonesManager.JsonExt;

        [JsonIgnore]
        public static readonly ModRecordSet Dummy = GetEmpty();

        public static int BaseBonesWeight = 1000;

        [JsonProperty]
        public string ID;

        [JsonIgnore]
        string IBonesElement.ID
        {
            get => ID;
            set => ID = value;
        }

        [JsonProperty]
        public string BonesModVersion;

        [JsonProperty]
        private ModRecord[] Records
        {
            get => ToArray();
            set
            {
                Clear();
                AddRange(value.IteratorSafe());
            }
        }

        [JsonIgnore]
        protected bool Static;

        private ModRecord[] _Items;
        protected override ModRecord[] Items
        {
            get => _Items;
            set => _Items = value;
        }

        public ModRecordSet()
            : base(ModRecord.EQComp, Coalescer<ModRecord>.Default)
        { }

        protected override void Resize(int Capacity)
        {
            if (Capacity == 0)
                Capacity = DefaultCapacity;

            Items ??= Pool.Rent(0);
            var array = Pool.Rent(Capacity);
            if (Size > 0)
            {
                Array.Copy(Items, 0, array, 0, Length);
                Array.Clear(Items, 0, Length);
                Pool.Return(Items);
            }

            Items = array;
            Size = array.Length;
        }

        protected void SetModRecords(IEnumerable<ModRecord> ModRecords, bool Clone = true)
        {
            Clear();
            EnsureCapacity(ModRecords?.Count() ?? 4);
            foreach (var modRecord in ModRecords.IteratorSafe())
            {
                var newModRecord = Clone
                    ? modRecord.Clone()
                    : modRecord
                    ;

                if (!Add(newModRecord)
                    && Clone)
                    newModRecord.Dispose();
            }
        }

        public static int? GetBonesWeight(ModRecordSet EnabledMods)
        {
            if (EnabledMods.IsNullOrEmpty())
                return null;

            int saveWeight = BaseBonesWeight;

            var modsDiffer = ModsDifferInfo.Get(EnabledMods, false);

            saveWeight += modsDiffer.EnabledWhereBonesDisabledCount * -1;
            saveWeight += modsDiffer.DisabledWhereBonesEnabledCount * -2;
            saveWeight += modsDiffer.UnavailableWhereBonesEnabledCount * -4;

            saveWeight += modsDiffer.EnabledWhereBonesEnabledCount * 3;

            /*if (Stats.Encountered is BonesStatSet encountered)
            {
                int timesEncountered = encountered.GetStatValue(OsseousAsh.Config.ID);
                // do something on the basis of times encountered maybe?
            }*/

            if (new XRL.Version(EnabledMods.BonesModVersion) is XRL.Version saveVersion
                && Utils.ModVersion is XRL.Version modVersion)
            {
                if (modVersion < saveVersion)
                    return null;

                if (modVersion.Build != saveVersion.Build)
                    return null;

                int versionDiff = Math.Max(0, modVersion.Revision - saveVersion.Revision);

                int diffReduction = 100;
                for (int i = 0; i < versionDiff; i++)
                {
                    if (diffReduction <= 0
                        || saveWeight <= 0)
                        break;

                    saveWeight -= diffReduction;

                    diffReduction *= 2;
                }
            }

            return Math.Max(1, saveWeight);
        }

        public int? GetBonesWeight()
            => GetBonesWeight(this)
            ;

        public ModRecordSet FromJToken(JToken JToken)
        {
            if (!CheckDispose())
                throw new InvalidOperationException($"Attempted to overwrite {nameof(Static)} {nameof(ModRecordSet)} with {nameof(FromJToken)}");

            try
            {
                JsonConvert.PopulateObject(JToken.ToString(), this);
            }
            catch (Exception x)
            {
                Utils.Error($"Failed to populate {GetType()?.ToStringWithGenerics() ?? "MISSING_TYPE"}", x);
                Utils.Log(JToken.ToString());
            }
            return this;
        }

        public async Task WriteToFileAsync(string FilePath)
            => await File.WriteAllTextAsync(FilePath, JsonConvert.SerializeObject(this, Formatting.Indented))
            ;
    }
}
