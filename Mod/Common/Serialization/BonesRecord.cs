using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

using Newtonsoft.Json;

using Platform.IO;

using UD_Bones_Folder.Mod.BonesSystem;
using UD_Bones_Folder.Mod.OsseousAsh;

using UnityEngine;

using XRL;
using XRL.UI;
using XRL.World;
using XRL.World.Parts;

using static UD_Bones_Folder.Mod.Const;

using GameObject = XRL.World.GameObject;

namespace UD_Bones_Folder.Mod.Serialization
{
    [JsonObject(MemberSerialization.OptOut)]
    [Serializable]
    public class BonesRecord : BasePooled<BonesRecord>
    {
        #region Pooled Getters

        public static BonesRecord Get(
            Guid UserID,
            string BonesID,
            SaveBonesJSON SaveBonesJSON,
            BonesSpec BonesSpec,
            BonesStats BonesStats,
            ModRecordSet ModConfig,
            byte[] SavGz
            )
        {
            var record = Get();
            record.UserID = UserID;
            record.BonesID = BonesID;
            record.SaveBonesJSON = SaveBonesJSON;
            record.BonesSpec = BonesSpec;
            record.BonesStats = BonesStats;
            record.ModConfig = ModConfig;
            if (SavGz != null)
                record.Size = Buffer.ByteLength(SavGz);
            return record;
        }

        public static BonesRecord Get(
            Guid UserID,
            string BonesID,
            SaveBonesJSON SaveBonesJSON,
            BonesSpec BonesSpec,
            BonesStats BonesStats,
            ModRecordSet ModConfig
            )
            => Get(
                UserID: UserID,
                BonesID: BonesID,
                SaveBonesJSON: SaveBonesJSON,
                BonesSpec: BonesSpec,
                BonesStats: BonesStats,
                ModConfig: ModConfig,
                SavGz: null)
            ;

        public static BonesRecord Get(
            SaveBonesJSON SaveBonesJSON,
            BonesSpec BonesSpec,
            BonesStats BonesStats,
            ModRecordSet ModConfig
            )
            => Get(
                UserID: Config?.ID ?? Guid.NewGuid(),
                BonesID: The.Game?.GameID,
                SaveBonesJSON: SaveBonesJSON,
                BonesSpec: BonesSpec,
                BonesStats: BonesStats,
                ModConfig: ModConfig,
                SavGz: null)
            ;

        public static BonesRecord Get(BonesRecord BonesRecord)
            => Get(
                UserID: BonesRecord.UserID,
                BonesID: BonesRecord.BonesID,
                SaveBonesJSON: BonesRecord.SaveBonesJSON.Clone(),
                BonesSpec: BonesSpec.Get(BonesRecord.BonesSpec),
                BonesStats: BonesStats.Get(BonesRecord.BonesStats),
                ModConfig: ModRecordSet.Get(BonesRecord.ModConfig))
            ;

        public static BonesRecord Get(SaveBonesInfo BonesInfo)
            => Get(
                UserID: BonesInfo.IsYou ? Configuration.Instance?.ID ?? Guid.Empty : Guid.Empty,
                BonesID: BonesInfo.ID,
                SaveBonesJSON: BonesInfo.JSON.Clone(),
                BonesSpec: BonesSpec.Get(BonesInfo.Spec),
                BonesStats: BonesStats.Get(BonesInfo.Stats),
                ModConfig: ModRecordSet.Get(BonesInfo.EnabledMods))
            ;

        #endregion

        [JsonIgnore]
        private static OsseousAsh.Configuration Config => OsseousAsh.Configuration.Instance;

        public Guid UserID;
        public string BonesID;
        public SaveBonesJSON SaveBonesJSON;
        public BonesSpec BonesSpec;
        public BonesStats BonesStats;
        public ModRecordSet ModConfig;
        public int Size;

        [JsonIgnore]
        public double SizeInKB => Size / 1000;

        [JsonIgnore]
        public double SizeInMB => Size / 1000000;

        public override string ToString()
            => $"{nameof(BonesID)}: {BonesID}, " +
            $"{nameof(SaveBonesJSON)}: {(SaveBonesJSON != null ? "not " : null)}null, " +
            $"{nameof(BonesSpec)}: {(BonesSpec != null ? "not " : null)}null, " +
            $"{nameof(BonesStats)}: {(BonesStats != null ? "not " : null)}null, " +
            $"{nameof(ModConfig)}: {(ModConfig != null ? "not " : null)}null, " +
            $"{nameof(Size)}: {Size.Things(typeof(byte).Name)}"
            ;

        public virtual IEnumerable<IBonesFile> YieldBonesFiles()
        {
            yield return SaveBonesJSON;
            yield return BonesSpec;
            yield return BonesStats;
            yield return ModConfig;
        }

        public virtual IEnumerable<IBonesFile> YieldBonesFiles(Predicate<IBonesFile> Where)
        {
            foreach (var bonesFile in YieldBonesFiles())
                if (Where?.Invoke(bonesFile) is true)
                    yield return bonesFile;
        }

        public override void OnDispose()
        {
            UserID = default;
            BonesID = null;
            SaveBonesJSON?.Dispose();
            SaveBonesJSON = null;
            BonesSpec?.Dispose();
            BonesSpec = null;
            BonesStats?.Dispose();
            BonesStats = null;
            ModConfig?.Dispose();
            ModConfig = null;
            Size = 0;
        }
    }
}
