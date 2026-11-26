using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Platform.IO;

using UD_Bones_Folder.Mod.BonesSystem;
using UD_Bones_Folder.Mod.OsseousAsh;
using UD_Bones_Folder.Mod.Serialization.PseudoTypes;
using UD_Bones_Folder.Mod.UI;

using UnityEngine;

using XRL;
using XRL.UI;
using XRL.World;
using XRL.World.Capabilities;
using XRL.World.Parts;

using static UD_Bones_Folder.Mod.Const;

using GameObject = XRL.World.GameObject;

namespace UD_Bones_Folder.Mod
{
    [JsonObject(MemberSerialization.OptIn)]
    [Serializable]
    public class BonesSpec
        : BasePooled<BonesSpec>
        , IBonesFile<BonesSpec>
    {
        #region Pooled Getters

        public static BonesSpec Get(
            string ID,
            string ZoneID,
            int ZoneZ,
            int ZoneTier,
            string ZoneTerrainType,
            int RegionTier,
            string TerrainTravelClass,
            int Level
            )
        {
            var bonesSpec = Get();
            bonesSpec.ID = ID;
            bonesSpec.ZoneID = ZoneID;
            bonesSpec.ZoneZ = ZoneZ;
            bonesSpec.ZoneTier = ZoneTier;
            bonesSpec.ZoneTerrainType = ZoneTerrainType;
            bonesSpec.RegionTier = RegionTier;
            bonesSpec.TerrainTravelClass = TerrainTravelClass;
            bonesSpec.Level = Level;
            return bonesSpec;
        }

        public static BonesSpec GetWild(
            string ID,
            string ZoneID
            )
            => Get(
                ID: ID,
                ZoneID: ZoneID,
                ZoneZ: -1,
                ZoneTier: -1,
                ZoneTerrainType: Wildcard,
                RegionTier: -1,
                TerrainTravelClass: Wildcard,
                Level: -1)
            ;

        public static BonesSpec Get(
            GameObject LunarRegent,
            Zone Zone
            )
        {
            var bonesSpec = GetWild(
                ID: The.Game?.GameID,
                ZoneID: Zone.ZoneID);

            if (LunarRegent != null)
                bonesSpec.Level = LunarRegent.Level;

            if (Zone != null)
            {
                bonesSpec.ZoneID = Zone.ZoneID;
                bonesSpec.ZoneZ = Zone.GetZoneZ();
                bonesSpec.ZoneTier = Zone.NewTier;
                CheckConvertToUnderGround(bonesSpec, Zone.GetTerrainObject());
            }

            if (LunarRegent?.IsPlayer() is true)
                bonesSpec.PerformWildCarding();

            return bonesSpec;
        }

        public static BonesSpec Get(GameObject LunarRegent)
            => Get(LunarRegent, LunarRegent.CurrentZone)
            ;

        public static BonesSpec Get(BonesSpec Source)
            => Get(
                ID: Source.ID,
                Level: Source.Level,
                ZoneID: Source.ZoneID,
                ZoneZ: Source.ZoneZ,
                ZoneTier: Source.ZoneTier,
                ZoneTerrainType: Source.ZoneTerrainType,
                RegionTier: Source.RegionTier,
                TerrainTravelClass: Source.TerrainTravelClass)
            ;

        public static BonesSpec Get(
            GameObject LunarRegent,
            PseudoZone PseudoZone
            )
        {
            var bonesSpec = GetWild(
                ID: The.Game?.GameID,
                ZoneID: PseudoZone.ZoneID);

            if (LunarRegent != null)
                bonesSpec.Level = LunarRegent.Level;

            if (PseudoZone != null)
            {
                bonesSpec.ZoneID = PseudoZone.ZoneID;
                bonesSpec.ZoneZ = PseudoZone.ZoneRequest.Z;
                bonesSpec.ZoneTier = PseudoZone.NewTier;

                CheckConvertToUnderGround(bonesSpec, PseudoZone);
            }

            if (LunarRegent?.IsPlayer() is true)
                bonesSpec.PerformWildCarding();

            return bonesSpec;
        }

        public static BonesSpec Get(string JSON)
        {
            var bonesSpec = Get();
            JsonConvert.PopulateObject(JSON, bonesSpec);
            return bonesSpec;
        }

        public static async Task<BonesSpec> GetAsync(string FilePath)
            => await File.ExistsAsync(FilePath)
            ? Get(await File.ReadAllTextAsync(FilePath))
            : null
            ;

        #endregion

        [Serializable]
        public enum ApproxDepth
        {
            /// <summary>Any</summary>
            Wildcard = -1,
            /// <summary>Strata 0-9</summary>
            Sky,
            /// <summary>Stratum 10</summary>
            Surface,
            /// <summary>Strata 11-20</summary>
            Shallow,
            /// <summary>Strata 21-40</summary>
            Deep,
            /// <summary>Strata 41-997</summary>
            Abyssal,
            /// <summary>Strata 998+</summary>
            CryoClone,
        }

        public class ApproxDepthEqualityComparer : EqualityComparer<ApproxDepth>
        {
            public override bool Equals(ApproxDepth x, ApproxDepth y)
                => EitherWildcard(x, y, ApproxDepth.Wildcard)
                || x == y
                ;

            public override int GetHashCode(ApproxDepth obj)
                => obj.GetHashCode()
                ;
        }

        public static ApproxDepthEqualityComparer DefaultApproxDepthEqualityComparer = new();

        [JsonIgnore]
        string IBonesFile.FileName => BonesManager.BonesSpecName;
        [JsonIgnore]
        string IBonesFile.Extension => BonesManager.JsonExt;

        [JsonIgnore]
        public static readonly BonesSpec Dummy
            = GetWild(Guid.Empty.ToString(), "BonesWorld.11.22.1.1.10")
            ;

        public static string MissingTerrainType => "Mystery";
        public static string Wildcard => "*";

        [JsonProperty]
        public string ID;

        [JsonIgnore]
        string IBonesElement.ID
        {
            get => ID;
            set => ID = value;
        }

        [JsonProperty]
        public int Level;

        [JsonProperty]
        public string ZoneID;
        [JsonProperty]
        public int ZoneZ;
        [JsonProperty]
        public int ZoneTier;

        [JsonProperty]
        public string ZoneTerrainType;
        [JsonProperty]
        public int RegionTier;
        [JsonProperty]
        public string TerrainTravelClass;

        private static bool CheckConvertToUnderGround(BonesSpec BonesSpec)
        {
            if (GetApproxDepth(BonesSpec.ZoneZ) >= ApproxDepth.Abyssal)
            {
                BonesSpec.RegionTier = Tier.Constrain(BonesSpec.RegionTier + 5);
                BonesSpec.ZoneTerrainType = "Underground";
                BonesSpec.TerrainTravelClass = "Underground";
                return true;
            }
            return false;
        }

        private static bool CheckConvertToUnderGround(
            BonesSpec BonesSpec,
            int RegionTier,
            string ZoneTerrainType,
            string TerrainTravelClass
            )
        {
            if (!CheckConvertToUnderGround(BonesSpec))
                return true;

            BonesSpec.RegionTier = RegionTier;
            BonesSpec.ZoneTerrainType = ZoneTerrainType;
            BonesSpec.TerrainTravelClass = TerrainTravelClass;
            return false;
        }

        private static bool CheckConvertToUnderGround(
            BonesSpec BonesSpec,
            GameObject ZoneTerrain
            )
            => CheckConvertToUnderGround(
                BonesSpec: BonesSpec,
                RegionTier: int.TryParse(ZoneTerrain.GetTag("RegionTier", "1"), out int regionTier)
                    ? regionTier
                    : -1,
                ZoneTerrainType: ZoneTerrain?.GetTagOrStringProperty("Terrain", null) ?? MissingTerrainType,
                TerrainTravelClass: ZoneTerrain?.GetPart<TerrainTravel>()?.TravelClass ?? "none")
            ;

        private static bool CheckConvertToUnderGround(
            BonesSpec BonesSpec,
            PseudoZone PseudoZone
            )
            => CheckConvertToUnderGround(
                BonesSpec: BonesSpec,
                RegionTier: PseudoZone.RegionTier,
                ZoneTerrainType: PseudoZone.ZoneTerrainType,
                TerrainTravelClass: PseudoZone.TerrainTravelClass)
            ;

        private bool SeededPerMyriadChance(string Field, int Chance)
            => BonesModeModule.SeededPerMyriadChance($"{nameof(BonesSpec)}::{ZoneID}::{Field}", Chance)
            ;

        private void PerformWildCarding()
        {
            if (ZoneID.IsNullOrEmpty())
                return;

            int originalTier = ZoneTier;

            if (SeededPerMyriadChance(nameof(ZoneZ), originalTier * 50))
                ZoneZ = -1;

            if (SeededPerMyriadChance(nameof(ZoneTier), originalTier * 200))
                ZoneTier = -1;

            if (SeededPerMyriadChance(nameof(ZoneTerrainType), originalTier * 50))
                ZoneTerrainType = Wildcard;

            if (SeededPerMyriadChance(nameof(RegionTier), originalTier * 200))
                RegionTier = -1;

            if (SeededPerMyriadChance(nameof(TerrainTravelClass), originalTier * 50))
                TerrainTravelClass = Wildcard;

            if (SeededPerMyriadChance(nameof(Level), originalTier * 100))
                Level = -1;
        }

        public static bool EitherWildcard<T>(T X, T Y, T Wildcard)
            => Equals(X, Wildcard)
            || Equals(Y, Wildcard)
            ;

        public bool SameAs(BonesSpec Other)
            => Other != null
            && ID == Other.ID
            && Level != 0
            && Level == Other.Level
            && ZoneID == Other.ZoneID
            && ZoneZ == Other.ZoneZ
            && ZoneTier == Other.ZoneTier
            && ZoneTerrainType == Other.ZoneTerrainType
            && RegionTier == Other.RegionTier
            && TerrainTravelClass == Other.TerrainTravelClass
            ;

        public static BonesSpec GetPlayerSpec(Zone Zone)
            => Get(The.Player, Zone)
            ;

        public static ApproxDepth GetApproxDepth(int ZoneZ)
            => ZoneZ switch
            {
                >= 998 => ApproxDepth.CryoClone,
                >= 41 => ApproxDepth.Abyssal,
                >= 21 => ApproxDepth.Deep,
                >= 11 => ApproxDepth.Shallow,
                10 => ApproxDepth.Surface,
                >= 0 => ApproxDepth.Sky,
                _ => ApproxDepth.Wildcard,
            };

        public ApproxDepth GetApproxDepth()
            => GetApproxDepth(ZoneZ);

        public static bool ZoneStrataWithinThreshold(int ZoneZ, int SpecZ)
            => DefaultApproxDepthEqualityComparer.Equals(GetApproxDepth(ZoneZ), GetApproxDepth(SpecZ))
            ;

        public static bool IsWithinLevel(int Level, int SpecLevel)
        {
            if ((Level / (double)Math.Max(1.0, SpecLevel)) < 0.85)
                return false;

            if ((SpecLevel / (double)Math.Max(1.0, Level)) < 0.85)
                return false;

            return true;
        }

        public bool IsWithinSpec(BonesSpec PlayerSpec)
        {
            if (SameAs(PlayerSpec))
                return true;

            if (!EitherWildcard(Level, PlayerSpec.Level, -1)
                && !IsWithinLevel(Level, PlayerSpec.Level))
                return false;

            if (!ZoneStrataWithinThreshold(ZoneZ, PlayerSpec.ZoneZ))
                return false;

            if (!EitherWildcard(ZoneTier, PlayerSpec.ZoneTier, -1)
                && Math.Abs(ZoneTier - PlayerSpec.ZoneTier) > 5)
                return false;

            if (!EitherWildcard(ZoneTerrainType, PlayerSpec.ZoneTerrainType, Wildcard)
                && ZoneTerrainType != PlayerSpec.ZoneTerrainType)
                return false;

            if (!EitherWildcard(RegionTier, PlayerSpec.RegionTier, -1)
                && RegionTier != PlayerSpec.RegionTier)
                return false;

            if (!EitherWildcard(TerrainTravelClass, PlayerSpec.TerrainTravelClass, Wildcard)
                && !EitherWildcard(TerrainTravelClass, PlayerSpec.TerrainTravelClass, "")
                && !EitherWildcard(TerrainTravelClass, PlayerSpec.TerrainTravelClass, null)
                && TerrainTravelClass != PlayerSpec.TerrainTravelClass)
                return false;

            return true;
        }

        public bool IsWithinSpec(Zone Zone)
            => IsWithinSpec(GetPlayerSpec(Zone))
            ;

        public override void OnDispose()
        {
            ID = null;
            Level = 0;
            ZoneID = null;
            ZoneZ = 0;
            ZoneTier = 0;
            ZoneTerrainType = null;
            RegionTier = 0;
            TerrainTravelClass = null;
        }

        public BonesSpec FromJToken(JToken JToken)
        {
            OnDispose();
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

        public static explicit operator RouteQuery(BonesSpec Operand)
        {
            if (Operand == null)
                return null;

            /*return new RouteQuery(
                RouteQuery: new RouteQueryPair[]
                {
                    new (nameof(Operand.BonesID), Operand.BonesID),
                    new (nameof(Operand.Level), Operand.Level),
                    new (nameof(Operand.ZoneID), Operand.ZoneID),
                    new (nameof(Operand.ZoneZ), Operand.ZoneZ),
                    new (nameof(Operand.ZoneTier), Operand.ZoneTier),
                    new (nameof(Operand.ZoneTerrainType), Operand.ZoneTerrainType),
                    new (nameof(Operand.RegionTier), Operand.RegionTier),
                    new (nameof(Operand.TerrainTravelClass), Operand.TerrainTravelClass),
                });*/

            return new(Operand);
        }
    }
}
