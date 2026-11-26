using System;
using System.Collections.Generic;
using System.Text;

using Newtonsoft.Json;

using UD_Bones_Folder.Mod.Serialization;

using XRL;

namespace UD_Bones_Folder.Mod
{
    [JsonObject(MemberSerialization.OptIn)]
    [Serializable]
    public class ModRecord : BasePooled<ModRecord>
    {
        #region Pooled Getters

        public static ModRecord Get(string ID, string Version, string Title)
        {
            var modRecord = Get();
            modRecord.ID = ID;
            modRecord.Version = Version;
            modRecord.Title = Title;
            return modRecord;
        }

        public static ModRecord Get(ModRecord Source)
            => Get(Source?.ID, Source?.Version, Source?.Title)
            ;


        public static ModRecord Get(ModInfo ModInfo)
        {
            if (ModInfo == null)
                return null;

            return Get(
                ID: ModInfo.ID,
                Title: GetDisplayName(ModInfo),
                Version: GetVersion(ModInfo));
        }

        #endregion

        public class EqualityComparer : CompositeEqualityComparer<ModRecord>
        {
            public override bool Equals(ModRecord x, ModRecord y)
                => x == null
                    || y == null
                ? (x == null) == (y == null)
                : x.ID == y.ID
                    && x.SemVer == y.SemVer
                ;

            public override int GetHashCode(ModRecord obj)
                => (obj?.ID?.GetHashCode() ?? 0)
                ^ (obj?.Version?.GetHashCode() ?? 0)
                ;
        }

        public static EqualityComparer EQComp = new();

        [JsonProperty]
        public string ID;
        [JsonProperty]
        public string Version;
        [JsonProperty]
        public string Title;

        [JsonIgnore]
        public XRL.Version SemVer => new(Version);

        public ModRecord Clone()
            => Get(this)
            ;

        public string GetDisplayName()
        {
            if (ID == null)
                return null;

            if (ID == string.Empty)
                return ID;

            if (!Title.IsNullOrEmpty())
                return Title;

            return ModManager.GetModTitle(ID);
        }

        public override string ToString()
        {
            string iD = ID;
            string displayName = GetDisplayName();
            string semVer = !Version.IsNullOrEmpty()
                ? $"v{SemVer}"
                : null
                ;

            string output = displayName;

            if (!semVer.IsNullOrEmpty())
                output += $" {semVer}";

            if (displayName != iD)
                output += $" ({iD})";

            return output;
        }

        public static ModRecord ParseString(string String)
        {
            if (String.IsNullOrEmpty())
                return null;

            if (!String.Contains("@@"))
                String += "@@0.0.0";

            string[] versionPair = String.Split("@@");

            bool rightSideTitle = versionPair[1].Contains(";;");

            string[] remainingPair = rightSideTitle
                ? versionPair[1].Split(";;")
                : versionPair[0].Split(";;")
                ;

            var modRecord = Get();
            modRecord.ID = rightSideTitle
                ? versionPair[0]
                : remainingPair[0]
                ;

            modRecord.Title = remainingPair.Length > 1
                ? remainingPair[1]
                : null
                ;

            modRecord.Version = rightSideTitle
                ? remainingPair[0]
                : versionPair[1]
                ;

            return modRecord;
        }

        public static string GetDisplayName(ModInfo ModInfo)
            => ModInfo?.Manifest?.Title
            ?? ModInfo?.WorkshopInfo?.Title
            ?? ModInfo?.ID
            ;

        public static string GetVersion(ModInfo ModInfo)
            => (ModInfo?.Manifest?.Version)?.ToString() is string version
                && !version.IsNullOrEmpty()
            ? version
            : "0.0.0"
            ;

        private static IEnumerable<ModRecord> GetWhere(IEnumerable<ModInfo> ModInfos, Predicate<ModRecord> Where = null)
        {
            foreach (var modInfo in ModInfos.IteratorSafe())
            {
                if (Get(modInfo) is ModRecord modRecord)
                {
                    if (Where?.Invoke(modRecord) is not false)
                        yield return modRecord;
                    else
                        modRecord.Dispose();
                }
            }
        }

        public static IEnumerable<ModRecord> YieldRunningMods(Predicate<ModRecord> Where = null)
            => GetWhere(ModManager.ActiveMods, Where)
            ;

        public static IEnumerable<ModRecord> YieldAvailableMods(Predicate<ModRecord> Where = null)
            => GetWhere(ModManager.Mods, Where)
            ;

        public string ToParsableString()
        {
            if (ID == null)
                return null;

            string output = ID;
            
            if (!Title.IsNullOrEmpty()
                && ID != Title)
                output += $";;{Title}";

            if (!Version.IsNullOrEmpty())
                output += $"@@{Version}";

            return output;
        }

        public override void OnDispose()
        {
            ID = null;
            Title = null;
            Version = null;
        }

        public static explicit operator string(ModRecord Operand)
            => Operand?.ToParsableString()
            ;

        public static explicit operator ModRecord(string Operand)
            => ParseString(Operand)
            ;
    }

}
