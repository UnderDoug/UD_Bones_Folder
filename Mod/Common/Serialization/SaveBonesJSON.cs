using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using ConsoleLib.Console;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Platform.IO;

using Qud.API;
using Qud.UI;

using UD_Bones_Folder.Mod.BonesSystem;
using UD_Bones_Folder.Mod.Logging;
using UD_Bones_Folder.Mod.OsseousAsh;
using UD_Bones_Folder.Mod.UI;

using XRL;
using XRL.World;
using XRL.World.Effects;
using XRL.World.Parts;

namespace UD_Bones_Folder.Mod
{
    [JsonObject(MemberSerialization.OptIn)]
    [Serializable]
    public class SaveBonesJSON
        : SaveGameJSON
        , IBonesFile<SaveBonesJSON>
        , IDisposable
    {
        #region Pooled

        [JsonIgnore]
        protected static readonly ConcurrentBag<SaveBonesJSON> UnusedPool = new();

        [JsonIgnore]
        protected bool Pooled;

        public static SaveBonesJSON Get()
        {
            lock (UnusedPool)
            {
                if (!UnusedPool.TryTake(out var result))
                    result = new() { Pooled = true };

                return result.Reuse();
            }
        }

        protected SaveBonesJSON Reuse()
        {
            if (!Pooled)
                throw new Exception($"Attempt to reuse {GetType()?.ToStringWithGenerics()} not in pool");

            Pooled = false;
            return this;
        }

        public virtual void OnDispose()
        {
            ID = null;

            IsYou = null;
            Handle = null;

            InfoVersion = 0;
            SaveVersion = 0;
            GameVersion = null;
            ModVersion = null;
            SaveTimeValue = 0L;

            Name = null;
            Level = 0;
            GenoSubType = null;
            GameMode = null;
            CharIcon = null;
            FColor = default;
            DColor = default;
            Location = null;
            InGameTime = null;
            Turn = 0;
            SaveTime = null;

            ZoneID = null;
            DeathReason = null;

            GenotypeName = null;
            SubtypeName = null;
            Blueprint = null;

            BonesSpec = null;

            Downloaded = null;

            BonesStats = null;

            _Size = null;

            CharIconSwapped = false;
            OriginalCharIcon = null;

            ModsEnabled = null;
            EnabledMods = null;
        }

        public void Dispose()
        {
            OnDispose();
            if (!Pooled)
            {
                Pooled = true;
                lock (UnusedPool)
                    UnusedPool.Add(this);
            }
        }

        #region Pooled Getters

        public static SaveBonesJSON GetDummy(BonesManagement.VisibilityModes VisibilityMode)
        {
            var bonesJSON = Get();
            bonesJSON.IsYou = true;
            bonesJSON.Handle = $"A Highlight Entropic Being";

            bonesJSON.ID = Guid.Empty.ToString();

            bonesJSON.SaveVersion = XRLGame.SaveVersion;
            bonesJSON.GameVersion = typeof(MainMenu).Assembly.GetName().Version.ToString();
            bonesJSON.ModVersion = Utils.ThisMod.Manifest.Version.ToString();

            bonesJSON.Name = $"Bones That Are Yet To Exist";
            bonesJSON.Level = 0;
            bonesJSON.GameMode = VisibilityMode.ToString();
            bonesJSON.CharIcon = "Mutations/amnesia.bmp";
            bonesJSON.FColor = 'K';
            bonesJSON.DColor = 'B'; //LocationType.TypeColor()[0];

            bonesJSON.Location = $"A yet to be played run";
            bonesJSON.InGameTime = $"{0:D2}:{0:D2}:{0:D2}";
            bonesJSON.Turn = 0;

            var now = DateTime.Now.ToUniversalTime();
            bonesJSON.SaveTimeValue = now.Ticks;
            bonesJSON.SaveTime = $"{now.ToLocalTime().ToLongDateString()} at {now.ToLocalTime().ToLongTimeString()}";

            bonesJSON.ZoneID = "BonesWorld.11.22.1.1.10";

            bonesJSON.DeathReason = $"They don't exist yet";
            bonesJSON.GenotypeName = "Future";
            bonesJSON.SubtypeName = "Bones";
            bonesJSON.Blueprint = "Humanoid";

            return bonesJSON;
        }

        public static async Task<SaveBonesJSON> GetAsync(
            XRLGame Game,
            IDeathEvent E,
            GameObject LunarRegent
            )
        {
            var bonesJSON = Get();

            using var setBatch = PooledBatch.GetWith(
                delegate ()
                {
                    bonesJSON.Handle = Configuration.Instance?.Handle ?? Configuration.DefaultHandle;
                    bonesJSON.ModVersion = Utils.ThisMod.Manifest.Version.ToString();
                    var localTimeNow = DateTime.Now;
                    bonesJSON.SaveTimeValue = localTimeNow.ToUniversalTime().Ticks;
                    bonesJSON.SaveTime = $"{localTimeNow.ToLongDateString()} at {localTimeNow.ToLongTimeString()}";
                },
                () => bonesJSON.SetGame(Game),
                () => bonesJSON.SetDeathEvent(E, LunarRegent),
                () => bonesJSON.SetLunarRegent(LunarRegent));

            await setBatch;

            return bonesJSON;
        }

        public static SaveBonesJSON Get(string JSON)
        {
            var bonesJSON = Get();
            JsonConvert.PopulateObject(JSON, bonesJSON);
            return bonesJSON;
        }

        public static async Task<SaveBonesJSON> GetAsync(string FilePath)
            => await File.ExistsAsync(FilePath)
            ? Get(await File.ReadAllTextAsync(FilePath))
            : null
            ;

        #endregion
        #endregion
        #region Instance Fields/Properties

        [JsonIgnore]
        string IBonesFile.FileName => BonesManager.BonesInfoName;
        [JsonIgnore]
        string IBonesFile.Extension => BonesManager.JsonExt;

        [JsonProperty(nameof(ID))]
        private string _ID // Base class member
        {
            get => ID;
            set => ID = value;
        }

        [JsonProperty] public bool? IsYou;
        [JsonProperty] public string Handle;

        [JsonProperty(nameof(InfoVersion))] // Base class member
        private int _InfoVersion
        {
            get => InfoVersion;
            set => InfoVersion = value;
        }

        [JsonProperty(nameof(SaveVersion))] // Base class member
        private int _SaveVersion
        {
            get => SaveVersion;
            set => SaveVersion = value;
        }

        [JsonProperty(nameof(GameVersion))] // Base class member
        private string _GameVersion
        {
            get => GameVersion;
            set => GameVersion = value;
        }

        [JsonProperty] public string ModVersion; // remove?
        [JsonProperty] public long SaveTimeValue; // Work out how to convert to sequelize TS

        [JsonProperty(nameof(Name))] // Base class member
        private string _Name
        {
            get => Name;
            set => Name = value;
        }

        [JsonProperty(nameof(Level))] // Base class member
        private int _Level
        {
            get => Level;
            set => Level = value;
        }

        [JsonProperty(nameof(GenoSubType))] // Base class member // remove
        private string _GenoSubType
        {
            get => GenoSubType;
            set => GenoSubType = value;
        }

        [JsonProperty(nameof(GameMode))] // Base class member
        private string _GameMode
        {
            get => GameMode;
            set => GameMode = value;
        }

        [JsonProperty(nameof(CharIcon))] // Base class member
        private string _CharIcon
        {
            get => CharIcon;
            set => CharIcon = value;
        }

        [JsonProperty(nameof(FColor))] // Base class member
        private char _FColor
        {
            get => FColor;
            set => FColor = value;
        }

        [JsonProperty(nameof(DColor))] // Base class member
        private char _DColor
        {
            get => DColor;
            set => DColor = value;
        }

        [JsonProperty(nameof(Location))] // Base class member
        private string _Location
        {
            get => Location;
            set => Location = value;
        }

        [JsonProperty(nameof(InGameTime))] // Base class member
        private string _InGameTime
        {
            get => InGameTime;
            set => InGameTime = value;
        }

        [JsonProperty(nameof(Turn))] // Base class member
        private long _Turn
        {
            get => Turn;
            set => Turn = value;
        }

        [JsonProperty(nameof(SaveTime))] // Base class member
        private string _SaveTime
        {
            get => SaveTime;
            set => SaveTime = value;
        }

        [JsonProperty] public string ZoneID; // Remove?
        [JsonProperty] public string DeathReason;

        [JsonProperty] public string GenotypeName;
        [JsonProperty] public string SubtypeName;
        [JsonProperty] public string Blueprint;

        [JsonProperty] public BonesSpec BonesSpec;

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool? Downloaded;

        [JsonProperty] public BonesStats BonesStats;

        [JsonProperty(nameof(Size))] private long? _Size;
        [JsonIgnore]
        public long Size
        {
            get => _Size.GetValueOrDefault();
            set => _Size = value;
        }

        [JsonIgnore] private bool CharIconSwapped;
        [JsonIgnore] private string OriginalCharIcon;

        // [JsonIgnore] private List<string> _ModsEnabled; // Base class member; to remember it exists
        [JsonProperty] public ModRecordSet EnabledMods;

        [JsonIgnore]
        string IBonesElement.ID
        {
            get => _ID;
            set => _ID = value;
        }

        #endregion

        public SaveBonesJSON()
            : base()
        {
            InfoVersion = 3;
        }

        public static SaveBonesInfo GetInfoFrom(
            SaveBonesJSON BonesJSON,
            string Directory,
            long SaveSize,
            bool IsDummy = false
            )
        {
            string saveSize = ((int)SaveSize).FormatBytes();
            if (BonesJSON == null)
                return SaveBonesInfo.Get(
                    Name: "Corrupt info file".Colored("R"),
                    Size: $"Total size: {saveSize}",
                    Info: "",
                    Directory: Directory);

            return SaveBonesInfo.Get(BonesJSON, Directory, saveSize, IsDummy);
        }

        public static SaveBonesInfo GetInfoFrom(
            SaveBonesJSON BonesJSON,
            IBonesSource BonesSource
            )
            => GetInfoFrom(
                    BonesJSON: BonesJSON,
                    Directory: BonesSource.SourceID,
                    SaveSize: BonesJSON.Size)
                .AddSource(BonesSource)
            ;

        public SaveBonesInfo GetInfoWithSource(IBonesSource BonesSource)
            => GetInfoFrom(
                BonesJSON: this,
                BonesSource: BonesSource)
            ;

        public static string GetGenoSubtype(SaveBonesJSON SaveBonesJSON)
            => Utils.DelimitedNotNullAggregator(SaveBonesJSON?.GenotypeName, SaveBonesJSON?.SubtypeName, " ")
            ;

        public string GetGenoSubtype()
            => GetGenoSubtype(this)
            ;

        public virtual SaveBonesJSON MarkAsOnline(Host Host)
        {
            Downloaded = true;
            return this;
        }

        protected virtual void SetGame(XRLGame Game)
        {
            var timeSpan = TimeSpan.FromTicks(Game._walltime);
            SaveVersion = XRLGame.SaveVersion;
            GameVersion = Game.GetType().Assembly.GetName().Version.ToString();
            ID = Game.GameID;
            GameMode = Game.GetStringGameState("GameMode", "Classic");
            InGameTime = $"{timeSpan.Hours:D2}:{timeSpan.Minutes:D2}:{timeSpan.Seconds:D2}";
            Turn = Game.Turns;
        }

        protected virtual void SetDeathEvent(IDeathEvent E, GameObject LunarRegent)
        {
            string deathReason = E.Reason.MakeDeathReasonThirdPersion();
            DeathReason = deathReason.StartReplace().AddObject(LunarRegent).ToString();
        }

        protected virtual void SetLunarRegent(GameObject LunarRegent)
        {
            using (Utils.ScopeDisposed<GameObject>.Get(() => LunarRegent.DeepCopy(), out var lunarRegent, go => go?.Obliterate()))
            {
                lunarRegent.RestorePristineHealth();
                lunarRegent.RemoveEffect<LiquidStained>();
                lunarRegent.RemoveEffect<LiquidCovered>();
                lunarRegent.Render.Visible = true;
                lunarRegent.SetIntProperty("NoStatusColor", 1);

                string lunarRegentName = LunarRegent.GetDisplayName(
                    Context: nameof(SaveBonesJSON),
                    AsIfKnown: true,
                    NoConfusion: true,
                    Short: true,
                    Reference: true);

                Name = lunarRegentName;

                var render = new BonesRender(lunarRegent.RenderForUI(nameof(SaveBonesInfo), true), HFlip: true);

                var colorChars = render.GetColorChars();
                var tileColor = colorChars.foreground;
                var detailColor = colorChars.detail;

                CharIcon = render.GetTile();
                FColor = tileColor;
                DColor = detailColor;
            }

            var zone = LunarRegent.CurrentZone;
            ZoneID = zone.ZoneID;

            var terrainObjectBlueprint = zone.GetTerrainObject()?.Blueprint ?? "strange terrain";
            string zoneTerrainType = BonesSpec.GetApproxDepth(zone.Z) switch
            {
                >= BonesSpec.ApproxDepth.Abyssal => "deep underground",
                > BonesSpec.ApproxDepth.Surface => $"subterranian {terrainObjectBlueprint}",
                BonesSpec.ApproxDepth.Surface => terrainObjectBlueprint,
                _ => $"{terrainObjectBlueprint} sky",
            };

            string location = null;
            if (zone.Z != 10)
                location += $"{zoneTerrainType}, ";

            Level = LunarRegent.Statistics["Level"].Value;

            Location = $"{location}{LoreGenerator.GenerateLandmarkDirectionsTo(ZoneID, The.Game.AlternateStart)}";

            _ = LunarRegent.GetGenoSubType(out var genotype, out var subtype);
            GenotypeName = genotype;
            SubtypeName = subtype;

            Blueprint = LunarRegent.Blueprint;
        }

        public bool IsCharIconSwapped()
            => CharIconSwapped
            ;

        public void HotSwapCharIcon()
        {
            if (CharIconSwapped)
            {
                CharIcon = OriginalCharIcon;
                CharIconSwapped = false;
            }
            else
            {
                OriginalCharIcon = CharIcon;
                CharIcon = Const.MAD_LUNAR_REGENT_TILE;
                CharIconSwapped = true;
            }
        }

        public void HotSwapCharIcon(Action EitherSideOf)
        {
            bool swappedIcon = IsCharIconSwapped();
            if (swappedIcon)
                HotSwapCharIcon();
            try
            {
                EitherSideOf.Invoke();
            }
            finally
            {
                if (swappedIcon)
                    HotSwapCharIcon();
            }
        }

        public async Task BeforeAfterWrite(Func<Task> EitherSideOf)
            => await HotSwapCharIconAsync(EitherSideOf)
            ;

        public async Task HotSwapCharIconAsync(Func<Task> EitherSideOf)
        {
            bool swappedIcon = IsCharIconSwapped();
            if (swappedIcon)
                HotSwapCharIcon();
            try
            {
                await EitherSideOf();
            }
            finally
            {
                if (swappedIcon)
                    HotSwapCharIcon();
            }
        }

        public SaveBonesJSON CopyTo(SaveBonesJSON Other)
        {
            Other.ID = ID;

            Other.IsYou = IsYou;
            Other.Handle = Handle;

            Other.InfoVersion = InfoVersion;
            Other.SaveVersion = SaveVersion;
            Other.GameVersion = GameVersion;
            Other.ModVersion = ModVersion;
            Other.SaveTimeValue = SaveTimeValue;

            Other.Name = Name;
            Other.Level = Level;
            // Other.GenoSubType = null;
            Other.GameMode = GameMode;
            Other.CharIcon = IsCharIconSwapped() ? OriginalCharIcon : CharIcon;
            Other.FColor = FColor;
            Other.DColor = DColor;
            Other.Location = Location;
            Other.InGameTime = InGameTime;
            Other.Turn = Turn;
            Other.SaveTime = SaveTime;

            Other.ZoneID = ZoneID;
            Other.DeathReason = DeathReason;

            Other.GenotypeName = GenotypeName;
            Other.SubtypeName = SubtypeName;
            Other.Blueprint = Blueprint;

            Other.Downloaded = Downloaded;

            Other._Size = _Size;

            Other.CharIconSwapped = CharIconSwapped;
            Other.OriginalCharIcon = OriginalCharIcon;

            // Other.BonesSpec = new(BonesSpec);
            // Other.BonesStats = new(BonesStats);
            // Other.ModsEnabled = null;
            // Other.EnabledMods = new(EnabledMods);

            return Other;
        }

        public SaveBonesJSON Clone()
            => CopyTo(Get())
            ;

        public SaveBonesJSON FromJToken(JToken JToken)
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
    }
}
