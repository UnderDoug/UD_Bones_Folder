using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using UD_Bones_Folder.Mod.Logging;
using UD_Bones_Folder.Mod.Serialization;

using XRL.Collections;

namespace UD_Bones_Folder.Mod
{
    [JsonObject(MemberSerialization.OptIn)]
    [JsonConverter(typeof(BonesStatSet.SetArrayConverter))]
    [Serializable]
    public class BonesStatSet : CoalescibleSet<BonesStat>
    {
        #region Pooled

        [JsonIgnore]
        protected static readonly ConcurrentBag<BonesStatSet> UnusedPool = new();

        [JsonIgnore]
        protected static readonly ArrayPool<BonesStat> DefaultPool = ArrayPool<BonesStat>.Shared;

        [JsonIgnore]
        protected bool Pooled;

        [JsonIgnore]
        protected virtual ArrayPool<BonesStat> Pool => DefaultPool;

        public static BonesStatSet Get()
        {
            lock (UnusedPool)
            {
                if (!UnusedPool.TryTake(out var result))
                    result = new() { Pooled = true };

                return result.Reuse();
            }
        }

        protected BonesStatSet Reuse()
        {
            if (!Pooled)
                throw new Exception($"Attempt to reuse {GetType()?.ToStringWithGenerics()} not in pool");

            Pooled = false;
            Items = Pool.Rent(DefaultCapacity);
            EqualityComparer = BonesStatEqualityComparer.DefaultComparer;
            Coalescer = Coalescer<BonesStat>.Default;
            return this;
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
            foreach (var bonesStat in this)
                bonesStat.Dispose();

            base.Dispose();
            if (!Pooled)
            {
                Pooled = true;
                lock (UnusedPool)
                    UnusedPool.Add(this);
            }
        }
        #region Pooled Getters

        public static BonesStatSet Get(IEnumerable<BonesStat> BonesStats, bool Clone = true)
        {
            var statSet = Get();
            statSet.EnsureCapacity(BonesStats?.Count() ?? 4);
            foreach (var bonesStat in BonesStats.IteratorSafe())
            {
                var newBonesStat = Clone
                    ? bonesStat.Clone()
                    : bonesStat
                    ;

                if (!statSet.Add(newBonesStat)
                    && Clone)
                    newBonesStat.Dispose();
            }
            return statSet;
        }

        public static BonesStatSet Get(BonesStatSet Source)
            => Get(Source.IteratorSafe())
            ;

        public static BonesStatSet Get(string JSON)
        {
            var bonesStats = Get();
            JsonConvert.PopulateObject(JSON, bonesStats);
            return bonesStats;
        }

        #endregion
        #endregion

        [HasRegisterMethodForDebug]
        public class SetArrayConverter : JsonConverter<BonesStatSet>
        {
            [ThreadStatic]
            private static bool _CannotRead;
            private bool CannotRead
            {
                get => _CannotRead;
                set => _CannotRead = value;
            }

            [ThreadStatic]
            private static bool _CannotWrite;
            private bool CannotWrite
            {
                get => _CannotWrite;
                set => _CannotWrite = value;
            }

            public override bool CanWrite => !CannotWrite;
            public override bool CanRead => !CannotRead;

            public SetArrayConverter()
                : base()
            { }

            [RegisterMethodForDebug(false)]
            public override BonesStatSet ReadJson(
                JsonReader Reader,
                Type ObjectType,
                BonesStatSet ExistingValue,
                bool HasExistingValue,
                JsonSerializer Serializer
                )
            {
                using var indent = new Indent();
                Debug.LogTypeMethod(
                    Indent: indent[1],
                    ArgPairs: new Debug.ArgPair[]
                    {
                        Debug.Arg(nameof(ObjectType), ObjectType.ToStringWithGenerics() ?? "MISSING_TYPE"),
                        Debug.Arg(nameof(ExistingValue), ExistingValue.GetNullString()),
                        Debug.Arg(nameof(HasExistingValue), HasExistingValue),
                    });

                if (HasExistingValue
                    || ExistingValue != null)
                    return ExistingValue;

                if (Reader.TokenType == JsonToken.StartArray)
                {
                    using (new Utils.PushValue<bool>(true, () => CannotRead, v => CannotRead = v))
                    {
                        if (JArray.Load(Reader) is JArray jArray)
                            return Get(jArray.Select(BonesStat.Get), Clone: false);
                    }
                }
                return Get();
            }

            [RegisterMethodForDebug(false)]
            public override void WriteJson(
                JsonWriter Writer,
                BonesStatSet Value,
                JsonSerializer Serializer
                )
            {
                using var indent = new Indent();
                Debug.LogTypeMethod(
                    Indent: indent[1],
                    ArgPairs: new Debug.ArgPair[]
                    {
                        Debug.Arg(nameof(Value), Value.GetNullString()),
                    });

                using (var value = Get())
                {
                    Serializer.Serialize(Writer, (Value ?? value).ToArray());
                }
            }
        }

        [Serializable]
        public class BonesStatEqualityComparer : CompositeEqualityComparer<BonesStat>
        {
            public static BonesStatEqualityComparer DefaultComparer => new();

            public BonesStatEqualityComparer()
                : base()
            { }

            public override bool Equals(BonesStat x, BonesStat y)
            {
                if (x == null
                    || y == null)
                    return (x == null) == (y == null);

                return x.SameAs(y);
            }

            public override int GetHashCode(BonesStat obj)
                => obj?.GetHashCode() ?? 0
                ;
        }

        private BonesStat[] _Items;
        protected override BonesStat[] Items
        {
            get => _Items;
            set => _Items = value;
        }

        protected BonesStatSet()
            : base(BonesStatEqualityComparer.DefaultComparer)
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

        public BonesStat GetStat(Guid UserID)
            => this.FirstOrDefault(stat => stat.UserID == UserID.ToString())
            ;

        public bool TryGetStat(Guid UserID, out BonesStat Stat)
            => (Stat = GetStat(UserID)) != null
            ;

        public bool IncrementStat(Guid UserID)
        {
            if (TryGetStat(UserID, out var stat)
                || Add(stat = BonesStat.Get(UserID, 0)))
            {
                stat.Increment();
                return true;
            }
            return false;
        }

        public int GetStatValue(Guid UserID)
            => GetStat(UserID)?.Value
            ?? 0
            ;

        public int GetStatTotal()
            => this.Aggregate(0, (a, n) => a + n.Value)
            ;

        public double GetPercentOfStat(Guid OsseousAshID)
            => GetStatTotal() is int statTotal
                && statTotal != 0
            ? GetStatValue(OsseousAshID) / statTotal
            : 0
            ;

        public IEnumerable<string> GetAllIDs(Predicate<BonesStat> Where = null)
        {
            foreach (var bonesStat in this)
                if (Where?.Invoke(bonesStat) is not false)
                    yield return bonesStat.UserID;
        }

        public bool HasValue(Guid OsseousAshID)
            => this.Any(stat => stat.UserID == OsseousAshID.ToString())
            ;
    }
}
