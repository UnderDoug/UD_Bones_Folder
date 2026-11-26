using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Platform.IO;
using StreamWriter = System.IO.StreamWriter;
using StreamReader = System.IO.StreamReader;

using ConsoleLib.Console;

using Qud.UI;

using XRL;
using XRL.Collections;
using XRL.UI;
using XRL.UI.Framework;
using XRL.World;
using XRL.World.Parts;
using XRL.World.Text;
using XRL.World.Text.Attributes;
using XRL.World.Text.Delegates;

using Event = XRL.World.Event;
using Stream = System.IO.Stream;

using UD_Bones_Folder.Mod.BonesSystem;
using UD_Bones_Folder.Mod.UI;
using UD_Bones_Folder.Mod.Serialization;

using static UD_Bones_Folder.Mod.Const;
using static UD_Bones_Folder.Mod.OsseousAsh.HostSet;
using System.Runtime.CompilerServices;
using UD_Bones_Folder.Mod.BonesSystem.BonesSource;
using UD_Bones_Folder.Mod.Logging;
using HarmonyLib;
using System.Reflection;
using System.Collections.Concurrent;

namespace UD_Bones_Folder.Mod.OsseousAsh
{
    [HasModSensitiveStaticCache]
    [HasRegisterMethodForDebug]
    [JsonConverter(typeof(Host.JsonConverter))]
    public class Host
        : BaseBonesSource
        , IComposite
        , IEquatable<Host>
        , IVomitable<Host>
        , IPooled<Host>
    {
        #region Debug Registration
        [RegistersMethodsForDebug]
        public static void doDebugRegistryFalse(DebugMethodRegistry Registry)
            => Registry.RegisterEachFalse(
                Type: typeof(Host),
                Methods: new string[]
                {
                    nameof(CreateWebRequest),
                    nameof(TryUpdateJwtToken),
                });

        [RegistersMethodsForDebug]
        public static void doDebugRegistryTrue(DebugMethodRegistry Registry)
            => Registry.RegisterEachTrue(
                Type: typeof(Host),
                Methods: new string[]
                {
                    nameof(SaveBones),
                });

        [RegistersMethodsForDebug]
        public static void doDebugRegistrySpecial(DebugMethodRegistry Registry)
        {
            Registry.RegisterEach(
                Type: typeof(Host),
                Entries: new MethodRegistryEntry[]
                {
                    // true
                    MethodRegistryEntry.NewAsyncEntry(typeof(Host), nameof(GetSessionAsync), true),

                    // false
                    MethodRegistryEntry.NewAsyncEntry(typeof(Host), nameof(ManageHostsOptionButtonWithSelectionAsync), false),
                    MethodRegistryEntry.NewAsyncEntry(typeof(Host), nameof(AskDoWhatWithHostAsync), false),
                    MethodRegistryEntry.NewAsyncEntry(typeof(Host), nameof(GetServerStatusAsync), false),
                    MethodRegistryEntry.NewAsyncEntry(typeof(Host), nameof(GetCanUpAsync), false),
                    MethodRegistryEntry.NewAsyncEntry(typeof(Host), nameof(GetUserAsync), false),
                    MethodRegistryEntry.NewAsyncEntry(typeof(Host), nameof(CheckRegisterUserAsync), false),
                    MethodRegistryEntry.NewAsyncEntry(typeof(Host), nameof(GetSaveBonesJSONsAsync), false),
                    MethodRegistryEntry.NewAsyncEntry(typeof(Host), nameof(GetSaveBonesInfosAsync), false),
                }
            );
        }
        #endregion
        #region Pooled

        [JsonIgnore]
        protected static ConcurrentBag<Host> UnusedPool => IPooled<Host>.UnusedPool;

        [JsonIgnore]
        protected bool Pooled;

        bool IPooled.Pooled { get => Pooled; set => Pooled = value; }

        public static Host Get()
        {
            lock (UnusedPool)
            {
                if (!UnusedPool.TryTake(out var result))
                    result = new() { Pooled = true };

                return result.Reuse();
            }
        }

        protected Host Reuse()
        {
            if (!Pooled)
                throw new Exception($"Attempt to reuse {GetType()?.ToStringWithGenerics()} not in pool");

            Pooled = false;
            return this;
        }

        public void OnDispose()
            => OnDispose(DisposePending: false)
            ;

        public void OnDispose(bool DisposePending)
        {
            Name = null;
            Port = null;
            Encrypted = false;
            Version = 0;
            Enabled = false;
            JwtToken = null;
            WrittenEnabled = false;
            ClearStatusCheckTimer();
            ClearBonesIDCacheTimer();
            lock (_BonesIDCacheLock)
            {
                BonesIDCache.Clear();
                BonesIDCache = null;
            }
            if (PendingUploadCache != null)
            {
                lock (PendingUploadCache)
                {
                    if (DisposePending)
                    {
                        lock (_PendingUploadsLock)
                        {
                            foreach (var pendingUpload in (PendingUploads?.Values).IteratorSafe())
                                pendingUpload.Dispose();
                        }
                    }

                    if (PendingUploadCache.ContainsKey(PendingUploadCacheKey))
                        PendingUploadCache.Remove(PendingUploadCacheKey);
                }
            }
            PendingUploadCacheKey = null;
            ClearReportsCache();
            SessionWarningIssued = false;
            User?.Dispose();
            User = null;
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

        public static Host GetDefault()
        {
            var host = Get();

            host.Name = "osseousash.cloud";
            host.Port = null;
            host.Encrypted = true;
            host.TimeoutMS = DEFAULT_TIMEOUT;
            host.MaxUploadAttempts = DEFAULT_MAX_UP_ATTEMPTS;
            host.Version = DEFAULT_VERSION;
            host.Enabled = false;

            return host;
        }

        public static Host Get(
            string Name,
            int? Port,
            bool Encrypted,
            int? TimeoutMS,
            int? MaxUploadAttempts,
            int? Version,
            bool? Enabled,
            string JwtToken,
            bool SessionWarningIssued,
            User User
            )
        {
            var host = Get();

            host.Name = Name;
            host.Port = Port;
            host.Encrypted = Encrypted;
            if (TimeoutMS.HasValue)
                host.TimeoutMS = TimeoutMS.GetValueOrDefault();
            if (MaxUploadAttempts.HasValue)
                host.MaxUploadAttempts = MaxUploadAttempts.GetValueOrDefault();
            if (Version.HasValue)
                host.Version = Version.GetValueOrDefault();
            if (Enabled.HasValue)
                host.Enabled = Enabled.GetValueOrDefault();
            host.JwtToken = JwtToken;
            host.SessionWarningIssued = SessionWarningIssued;
            host.User = User;

            return host;
        }

        public static Host Get(
            string Name,
            int? Port,
            bool Encrypted,
            int? Version
            )
            => Get(
                Name: Name,
                Port: Port,
                Encrypted: Encrypted,
                TimeoutMS: null,
                MaxUploadAttempts: null,
                Version: Version,
                Enabled: null,
                JwtToken: null,
                SessionWarningIssued: false,
                User: null)
            ;

        public static Host Get(string HostName)
        {
            var host = Get();
            Parse(HostName, out host.Name, out host.Port, out host.Encrypted, out host.Version);
            return host;
        }

        public static Host Get(HostJSON Source)
        {
            var host = Get();

            host.Name = Source.Name;
            host.Port = Source.Port;
            host.Encrypted = Source.Encrypted;
            host.TimeoutMS = Source.TimeoutMS;
            host.MaxUploadAttempts = Source.MaxUploadAttempts;
            host.Version = Source.Version;
            host.Enabled = Source.Enabled;
            host.JwtToken = Source.JwtToken;
            host.SessionWarningIssued = false;
            host.User = Source.User;

            return host;
        }

        public static Host Get(
            string HostName,
            string JwtToken = null,
            int TimeoutMS = DEFAULT_TIMEOUT,
            int MaxUploadAttempts = DEFAULT_MAX_UP_ATTEMPTS
            )
        {
            var host = Get(
                Name: null,
                Port: null,
                Encrypted: default,
                TimeoutMS: TimeoutMS,
                MaxUploadAttempts: MaxUploadAttempts,
                Version: null,
                Enabled: null,
                JwtToken: JwtToken,
                SessionWarningIssued: false,
                User: null);

            Parse(
                HostName: HostName,
                Name: out host.Name,
                Port: out host.Port,
                Encrypted: out host.Encrypted,
                Version: out host.Version);

            return host;
        }

        #endregion
        #endregion

        public class JsonConverter : JsonConverter<Host>
        {
            #region Debug Registration
            [RegistersMethodsForDebug]
            public static void doDebugRegistry(DebugMethodRegistry Registry)
                => Registry.RegisterEach(
                    Type: typeof(JsonConverter),
                    MethodNameValues: new()
                    {
                        { nameof(ReadJson), false },
                        { nameof(WriteJson), false },
                    });
            #endregion

            [ThreadStatic]
            private static bool _CannotWrite;

            private bool CannotWrite
            {
                get => _CannotWrite;
                set => _CannotWrite = value;
            }

            public override bool CanWrite => !CannotWrite;

            public JsonConverter()
                : base()
            { }

            public override Host ReadJson(
                JsonReader Reader,
                Type ObjectType,
                Host ExistingValue,
                bool HasExistingValue,
                JsonSerializer Serializer
                )
            {
                using var indent = new Indent();
                Debug.LogTypeMethod(
                    Indent: indent[1],
                    ArgPairs: new Debug.ArgPair[]
                    {
                        Debug.Arg(nameof(ObjectType), ObjectType),
                        Debug.Arg(nameof(HasExistingValue), HasExistingValue),
                    });

                if (Reader.TokenType == JsonToken.StartObject)
                {
                    ExistingValue ??= Get();
                    using (var hostJSON = HostJSON.Get())
                    {
                        Serializer.Populate(Reader, hostJSON);
                        hostJSON.CopyTo(ref ExistingValue);
                    }
                    return ExistingValue;
                }
                return null;
            }

            public override void WriteJson(
                JsonWriter Writer,
                Host Value,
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

                using (new Utils.PushValue<bool>(true, () => CannotWrite, v => CannotWrite = v))
                {
                    using (var hostJSON = Value?.ToJSON())
                    {
                        Serializer.Serialize(Writer, Value);
                    }
                }
            }
        }

        [Serializable]
        public enum WebMethods
        {
            Unsupported,
            POST,
            GET,
            PUT,
            DELETE,
        }

        [Serializable]
        public enum ConnectionLevels
        {
            None,
            Disabled,
            NotResponding,
            DownloadOnly,
            Running,
        }

        public static Host DefaultHost => GetDefault();

        private static readonly object _HostJwtTokensLock = new();
        private static StringMap<string> HostJwtTokens = new();

        public const int DEFAULT_VERSION = 1;
        public const int DEFAULT_TIMEOUT = 3000;
        public const int DEFAULT_MAX_UP_ATTEMPTS = 5;
        public const int DEFAULT_MAX_SAV_GZ_TOKEN_LIFE = 180000;

        public const string JWT_HEADER = "jwt_token_header";
        public const string OBFS_PASSWORD = "********";
        public const string JWT_INVALID = "INVALID";
        public static long SeverStatusCheckInterval => 300000;

        private static int CurrentHostID = 0;

        public static readonly object _PendingUploadCacheLock = new();
        public static Dictionary<string, Dictionary<string, PendingUpload>> PendingUploadCache = new();

        public static string status => nameof(status);
        public static string canUp => nameof(canUp);
        public static string Bones => nameof(Bones);
        public static string ID => CombineRoute(Bones, nameof(ID));
        public static string IDs => CombineRoute(Bones, nameof(IDs));
        public static string Info => CombineRoute(Bones, nameof(Info));
        public static string Infos => CombineRoute(Bones, nameof(Infos));
        public static string Spec => CombineRoute(Bones, nameof(Spec));
        public static string Specs => CombineRoute(Bones, nameof(Specs));
        public static string SavGz => CombineRoute(Bones, nameof(SavGz));
        public static string Stats => CombineRoute(Bones, nameof(Stats));
        public static string Download => CombineRoute(Bones, nameof(Download));
        public static string Report => nameof(Report);
        public static string Reports => nameof(Reports);
        public static string ReportCheck => CombineRoute(Report, "Check");

        public static Guid UserID => Configuration.Instance?.ID ?? Guid.Empty;

        [NoVomit]
        public bool OptIn => true;

        private int? _HostID;
        [DoVomit]
        private int HostID => _HostID ??= CurrentHostID++;

        /// <summary>
        /// Name of the host, excluding protocol and any port number.
        /// </summary>
        [DoVomit]
        public string Name;

        /// <summary>
        /// Optional port number for host.
        /// </summary>
        [DoVomit]
        public int? Port;

        /// <summary>
        /// Determines http or https.
        /// </summary>
        [DoVomit]
        public bool Encrypted;

        /// <summary>
        /// The number of milliseconds to wait for a response.
        /// </summary>
        [DoVomit]
        public int TimeoutMS = DEFAULT_TIMEOUT;

        /// <summary>
        /// The maximum number number of times an upload should be attempted before being considered to have failed.
        /// </summary>
        [DoVomit]
        public int MaxUploadAttempts = DEFAULT_MAX_UP_ATTEMPTS;

        /// <summary>
        /// The API version this host expects to connect to.
        /// </summary>
        [DoVomit]
        public int Version;

        /// <summary>
        /// The Routes made available by the API this host will connect to.
        /// </summary>
        [DoVomit]
        public RouteSet Routes => VersionRoutes.GetFor(Version);

        /// <summary>
        /// Indicates whether or not this host should be utilised.
        /// </summary>
        [DoVomit]
        public bool Enabled;

        [DoVomit(nameof(JwtToken))]
        private string _JwtToken;
        /// <summary>
        /// The JwtToken holding the current authentication session with this host. 
        /// </summary>
        /// <remarks>
        /// Default behaviour refreshes the token every time it's used in order to reduce the frequency at which a new session needs to be established.
        /// </remarks>
        public string JwtToken
        {
            get
            {
                lock (_HostJwtTokensLock)
                    return HostJwtTokens.GetValue(SourceID);
            }
            set
            {
                bool write = IsBuilt && _JwtToken != value;
                _JwtToken = value;
                lock (_HostJwtTokensLock)
                    HostJwtTokens[SourceID] = _JwtToken;
                if (write
                    && this.TryGetHostSet(out var hostSet))
                    hostSet.Write();
            }
        }

        /// <summary>
        /// An object representation of the User as it appears on the server.
        /// </summary>
        [DoVomit]
        public User User;

        [DoVomit]
        private bool IsBuilt;

        [DoVomit]
        public bool HasSession => !JwtToken.IsNullOrEmpty();

        private string BuiltString => !IsBuilt
            ? " Unbuilt"
            : null
            ;

        [DoVomit]
        private bool? WrittenEnabled;

        [DoVomit]
        public bool IsOnCooldown => IsBuilt
            && !Enabled
            && WrittenEnabled.HasValue
            && WrittenEnabled.GetValueOrDefault()
            && StatusCheckTimer != null
            ;

        [DoVomit]
        public bool IsRunning
            => VersionRoutes.Init
            && GetServerStatus()
            ;

        [DoVomit]
        [JsonIgnore]
        public bool CanUp => GetCanUp();

        public ConnectionLevels ConnectionLevel
        {
            get
            {
                if (!Enabled)
                    return ConnectionLevels.Disabled;

                if (!IsRunning)
                    return ConnectionLevels.NotResponding;

                if (!CanUp)
                    return ConnectionLevels.DownloadOnly;

                return ConnectionLevels.Running;
            }
        }

        public string ConnectionColor => GetConnectionColor(ConnectionLevel);

        public string ServerStatusString
        {
            get
            {
                var connectionLevel = ConnectionLevel;
                return GetConnectionString(connectionLevel).Colored(GetConnectionColor(connectionLevel));
            }
        }

        private readonly object _StatusCheckTimerLock = new();
        private Timer StatusCheckTimer;
        private TimerCallback StatusCheckCallback => delegate (object state)
        {
            if (!IsBuilt)
                return;

            if (!WrittenEnabled.HasValue)
            {
                Utils.InfoTimestamp($"[{nameof(HostID)}: {HostID}] {nameof(StatusCheckCallback)}: " +
                    $"{GetHostNameWithProtocol()} lacks a {nameof(WrittenEnabled)} value - Clearing timer");
                ClearStatusCheckTimer(ref StatusCheckTimer, Indent: 1);
                return;
            }

            if (!Enabled
                && WrittenEnabled.GetValueOrDefault())
            {
                Enabled = true;
                try
                {
                    if (IsRunning)
                    {
                        WrittenEnabled = null;
                        // ClearReportsCache();
                        Utils.InfoTimestamp($"[{nameof(HostID)}: {HostID}] {nameof(StatusCheckCallback)}: " +
                            $"Connection re-established to {GetHostNameWithProtocol()} - Re-enabled");
                        ClearStatusCheckTimer(ref StatusCheckTimer, Indent: 1);
                    }
                    else
                        Enabled = false;
                }
                catch (Exception x)
                {
                    Utils.ErrorTimestamp($"[{nameof(HostID)}: {HostID}] {nameof(StatusCheckCallback)} Checking Status", x);
                    Enabled = false;
                }
            }
            else
            {
                Utils.InfoTimestamp($"[{nameof(HostID)}: {HostID}] {nameof(StatusCheckCallback)}: " +
                    $"{GetHostNameWithProtocol()} is already enabled, or {nameof(WrittenEnabled)} is false - Clearing timer");
                ClearStatusCheckTimer(ref StatusCheckTimer, Indent: 1);
            }
        };

        private readonly object _BonesIDCacheLock = new();
        private List<string> BonesIDCache = new();

        private Timer BonesIDCacheTimer;

        private readonly object _ReportsCacheLock = new();
        private IEnumerable<Report> _ReportsCache;
        public IEnumerable<Report> ReportsCache => _ReportsCache ??= GetBonesReports();

        private string PendingUploadCacheKey;

        public readonly object _PendingUploadsLock = new();
        public Dictionary<string, PendingUpload> PendingUploads
        {
            get
            {
                lock (_PendingUploadCacheLock)
                {
                    if (!PendingUploadCache.ContainsKey(PendingUploadCacheKey))
                        PendingUploadCache[PendingUploadCacheKey] = new();

                    return PendingUploadCache[PendingUploadCacheKey];
                }
            }
        }

        public sealed override IBonesSource.SourceType Type => IBonesSource.SourceType.Online;

        public override string SourceID => NameWithPort(Name, Port);

        public override string DisplayName => $"{Type.Tag()} {SourceID}";
        public override IRenderable Icon
            => new Renderable(
                Tile: "Mutations/gas_generation.bmp",
                ColorString: $"&K",
                TileColor: $"&K",
                DetailColor: 'y')
            ;

        public override bool CanLoad
            => Options.EnableOsseousAshDownloads
            && IsRunning
            ;

        public override bool CanSave
            => Options.EnableOsseousAshUploads
            && IsRunning
            && CanUp
            ;

        public override string BlurbDisplayName => $"{SourceID.Colored(IBonesSource.SourceType.Online.GetColor())}";
        public override string BlurbSavedVerb => "uploaded to";

        public bool SessionWarningIssued;

        public Host()
            : base()
        {
            TimeoutMS = DEFAULT_TIMEOUT;
            MaxUploadAttempts = DEFAULT_MAX_UP_ATTEMPTS;
            Version = DEFAULT_VERSION;
            Enabled = true;
            PendingUploadCacheKey = Guid.NewGuid().ToString();
        }

        #region Timeout Handling

        private static void ClearStatusCheckTimer(ref Timer StatusCheckTimer, int Indent = 0)
        {
            if (StatusCheckTimer is not null)
            {
                if (Indent == 0)
                    Utils.Info($"Cleared {nameof(StatusCheckTimer)}");
                else
                    Utils.Log($"{Indent.Indent()}Cleared {nameof(StatusCheckTimer)}");
            }

            StatusCheckTimer?.Dispose();
            StatusCheckTimer = null;
        }

        private void ClearStatusCheckTimer(int Indent = 0)
        {
            lock (_StatusCheckTimerLock)
            {
                ClearStatusCheckTimer(ref StatusCheckTimer, Indent);
            }
        }

        public void ManuallyClearStatusCheckTimer(string ReasonForOverride = "manually overridden")
        {
            lock (_StatusCheckTimerLock)
            {
                if (!WrittenEnabled.HasValue)
                {
                    Utils.InfoTimestamp($"[{nameof(HostID)}: {HostID}] {nameof(StatusCheckCallback)}: {GetHostNameWithProtocol()} lacks a {nameof(WrittenEnabled)} value - Clearing timer");
                    ClearStatusCheckTimer(Indent: 1);
                    return;
                }

                if (!Enabled
                    && WrittenEnabled.GetValueOrDefault())
                {
                    Enabled = true;
                    try
                    {
                        if (IsRunning)
                        {
                            WrittenEnabled = null;
                            Utils.InfoTimestamp($"[{nameof(HostID)}: {HostID}] {nameof(StatusCheckCallback)}: {ReasonForOverride}");
                            ClearStatusCheckTimer(Indent: 1);
                        }
                        else
                            Enabled = false;
                    }
                    catch (Exception x)
                    {
                        Utils.ErrorTimestamp($"[{nameof(HostID)}: {HostID}] {nameof(StatusCheckCallback)} Checking Status", x);
                        Enabled = false;
                    }
                }
                else
                {
                    Utils.InfoTimestamp($"[{nameof(HostID)}: {HostID}] {nameof(StatusCheckCallback)}: " +
                        $"{GetHostNameWithProtocol()} is already enabled, or {nameof(WrittenEnabled)} is false - Clearing timer");
                    ClearStatusCheckTimer(Indent: 1);
                }
            }
        }

        private static void SetupStatusCheckTimer(ref Timer StatusCheckTimer, Host Host, int Indent = 0)
        {
            if (!Host.IsBuilt)
            {
                ClearStatusCheckTimer(ref StatusCheckTimer, Indent);
                return;
            }

            if (StatusCheckTimer is null)
            {
                Host.WrittenEnabled = Host.Enabled;
                Host.Enabled = false;
                StatusCheckTimer = new Timer(Host.StatusCheckCallback, null, SeverStatusCheckInterval, SeverStatusCheckInterval);

                string successMessage = $"Timer for {Host.GetHostNameWithProtocol()} set up successfully.";
                if (Indent == 0)
                    Utils.InfoTimestamp($"[{nameof(HostID)}: {Host.HostID}] {nameof(SetupStatusCheckTimer)}: {successMessage}");
                else
                    Utils.Log($"{Indent.Indent()}{successMessage}");
            }
            else
            {
                string failureMessage = $"Timer for {Host.GetHostNameWithProtocol()} already exists.";
                if (Indent == 0)
                    Utils.InfoTimestamp($"[{nameof(HostID)}: {Host.HostID}] {nameof(SetupStatusCheckTimer)}: {failureMessage}");
                /*else
                    Utils.Log($"{Indent.Indent()}{failureMessage}");*/
            }
        }

        private void SetupStatusCheckTimer(int Indent = 0)
        {
            lock (_StatusCheckTimerLock)
            {
                SetupStatusCheckTimer(ref StatusCheckTimer, this, Indent);
            }
        }

        private bool HandleTimeoutWebException(WebException X, string URI, int? Timeout)
        {
            if (X.Status == WebExceptionStatus.Timeout)
            {
                string inner = null;
                if (X.InnerException is Exception iX)
                    inner = $" Inner: {iX}";
                Utils.InfoTimestamp($"[{nameof(HostID)}: {HostID}{BuiltString}] Timed out getting status from {URI} ({GetTimeoutString(Timeout)}).{inner}");
                if (IsBuilt)
                    SetupStatusCheckTimer(Indent: 1);

                return true;
            }
            return false;
        }

        private static void SetUpBonesIDCacheTimer(ref Timer BonesIDCacheTimer, ref List<string> BonesIDCache, TimerCallback TimerCallback)
        {
            ClearBonesIDCacheTimer(ref BonesIDCacheTimer);
            BonesIDCacheTimer = new Timer(
                callback: TimerCallback,
                state: BonesIDCache,
                dueTime: 300000,
                period: 300000);
        }

        private void SetUpBonesIDCacheTimer(TimerCallback TimerCallback)
        {
            lock (_BonesIDCacheLock)
            {
                SetUpBonesIDCacheTimer(ref BonesIDCacheTimer, ref BonesIDCache, TimerCallback);
            }
        }

        private static void ClearBonesIDCache(ref List<string> BonesIDCache)
        {
            BonesIDCache ??= new();
            BonesIDCache.Clear();
        }

        public void ClearBonesIDCache()
        {
            lock (_BonesIDCacheLock)
                ClearBonesIDCache(ref BonesIDCache);
        }

        private static void ClearBonesIDCacheTimer(ref Timer BonesIDCacheTimer, int Indent = 0)
        {
            BonesIDCacheTimer?.Dispose();
            BonesIDCacheTimer = null;
        }

        private void ClearBonesIDCacheTimer(int Indent = 0)
        {
            lock (_BonesIDCacheLock)
                ClearBonesIDCacheTimer(ref BonesIDCacheTimer, Indent);
        }

        #endregion

        public void ClearReportsCache()
        {
            // OsseousAsh.ClearReportsCache();
            lock (_ReportsCacheLock)
                _ReportsCache = null;
        }

        public static void Parse(string HostName, out string Name, out int? Port, out bool Encrypted, out int Version)
        {
            if (HostName.IsNullOrEmpty())
                throw new ArgumentNullException(nameof(HostName));

            Port = null;
            Encrypted = false;
            Version = DEFAULT_VERSION;

            Name = HostName;
            if (Name.StartsWith("http"))
            {
                Name = Name[4..];
                Encrypted = Name[0] == 's';
                if (Encrypted)
                    Name = Name[1..];
            }
            if (Name.StartsWith(":"))
                Name = Name[1..];

            while (Name.StartsWith('/'))
                Name = Name[1..];

            string baseRoute = null;
            if (Name.TrySplitOut(":", out Name, out string port))
            {
                if (port.IndexOf("/") is int slashIndex
                    && slashIndex >= 0)
                {
                    baseRoute = port[^slashIndex..];
                    port = port[..slashIndex];
                }

                if (!port.IsNullOrEmpty())
                {
                    if (int.TryParse(port, out int portInt))
                        Port = portInt;
                    else
                        Utils.Warn($"Failed to parse {nameof(port)} {port} to {typeof(int).Name}");
                }
            }
            if (baseRoute == null
                && Name.TrySplitOut("/", out Name, out baseRoute))
            {
                if (baseRoute.Split("/") is string[] splitRout)
                {
                    if (splitRout.Any(s => s.EqualsNoCase("api")))
                    {
                        Version = -1;
                        foreach (var routePart in splitRout)
                        {
                            if (routePart.StartsWith("v")
                                && routePart.Length > 1)
                            {
                                if (int.TryParse(routePart[1..], out Version))
                                    break;
                                else
                                    Utils.Warn($"Failed to parse {nameof(routePart)} {routePart} to {typeof(int).Name} for {nameof(Version)}");
                            }
                        }
                    }
                }
                else
                if (baseRoute.Contains("api"))
                {
                    baseRoute = baseRoute.Replace("api", "");
                    if (baseRoute.StartsWith("v")
                        && baseRoute.Length > 1)
                    {
                        if (!int.TryParse(baseRoute[1..], out Version))
                        {
                            Version = -1;
                            Utils.Warn($"Failed to parse {nameof(baseRoute)}[1..] {baseRoute[1..]} to {typeof(int).Name} for {nameof(Version)}");
                        }
                    }
                }
            }
            if (Name.EndsWith("/"))
                Name = Name[..^1];
        }

        public static bool TryParse(string HostName, out Host Host)
        {
            Host = null;
            try
            {
                Host = Get(HostName: HostName);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void HotSwapEnabledWhile(Action Action)
        {
            bool enabled = Enabled;
            if (WrittenEnabled.HasValue)
                Enabled = WrittenEnabled.GetValueOrDefault();

            Action?.Invoke();

            Enabled = enabled;
        }

        public async Task HotSwapEnabledWhileAsync(Task Task)
        {
            bool enabled = Enabled;
            if (WrittenEnabled.HasValue)
                Enabled = WrittenEnabled.GetValueOrDefault();

            await Task;

            Enabled = enabled;
        }

        public void HotSwapEnabled(ref Dictionary<Host, bool?> Enableds)
        {
            Enableds ??= new();
            if (!Enableds.TryGetValue(this, out bool? enabled))
                enabled = (Enableds[this] = null);

            if (enabled.HasValue)
            {
                Enabled = enabled.GetValueOrDefault();
                Enableds[this] = null;
                return;
            }

            Enableds[this] = Enabled;
            if (WrittenEnabled.HasValue)
                Enabled = WrittenEnabled.GetValueOrDefault();
        }

        public string GetEnabledCheckbox()
            => WrittenEnabled.HasValue
            ? WrittenEnabled.GetValueOrDefault().GetCheckboxText(nameof(Enabled), "K")
            : Enabled.GetCheckboxText(nameof(Enabled))
            ;

        public bool GetEnabledValueForMenu()
            => WrittenEnabled
            ?? Enabled
            ;

        public static Host Clone(Host Host, bool? SetBuiltTo)
        {
            if (Host == null)
                throw new ArgumentNullException(nameof(Host));

            var newHost = Get();

            Host.CopyTo(ref newHost, SetBuiltTo);
            return newHost;
        }

        public static Host Clone(Host Host)
            => Clone(Host, null)
            ;

        public Host Clone(bool? SetBuiltTo)
            => Clone(this, SetBuiltTo)
            ;

        public Host Clone()
            => Clone((bool?)null)
            ;

        public static void CopyTo(
            Host Source,
            ref Host Destination,
            bool? SetBuiltTo = null,
            bool DisposeSource = false
            )
        {
            if (Source == null)
                return;

            if (Destination == null)
            {
                Destination = Source.Clone();
                return;
            }

            Destination.PendingUploadCacheKey = Source.PendingUploadCacheKey;

            Destination.Name = Source.Name;
            Destination.Port = Source.Port;
            Destination.Encrypted = Source.Encrypted;
            Destination.TimeoutMS = Source.TimeoutMS;
            Destination.Enabled = Source.Enabled;
            Destination.JwtToken = Source.JwtToken;
            Destination.User = Source.User?.Clone();

            Destination.IsBuilt = Source.IsBuilt;

            if (SetBuiltTo.HasValue)
            {
                if (SetBuiltTo.GetValueOrDefault())
                    Destination.Build(Ping: false);
                else
                    Destination.Unbuild();
            }

            if (Destination.WrittenEnabled.HasValue)
                Destination.WrittenEnabled = Source.Enabled;

            if (Destination.IsBuilt)
            {
                lock (Source._StatusCheckTimerLock)
                {
                    if (Source.StatusCheckTimer is not null)
                    {
                        Destination.Enabled = Source.WrittenEnabled.GetValueOrDefault();
                        lock (Destination._StatusCheckTimerLock)
                        {
                            ClearStatusCheckTimer(ref Destination.StatusCheckTimer);
                            SetupStatusCheckTimer(ref Destination.StatusCheckTimer, Destination);
                        }
                    }
                }
            }

            Destination.SessionWarningIssued = Source.SessionWarningIssued;

            if (DisposeSource)
                Source?.Dispose();
        }

        public void CopyTo(
            ref Host Destination,
            bool? SetBuiltTo = null,
            bool ThenDispose = false
            )
            => CopyTo(this, ref Destination, SetBuiltTo, ThenDispose)
            ;

        public void CopyTo(
            Host Destination,
            bool? SetBuiltTo = null,
            bool ThenDispose = false
            )
            => CopyTo(this, ref Destination, SetBuiltTo, ThenDispose)
            ;

        public static Host GetFrom(HostJSON HostJSON)
            => Get(HostJSON)
            ;

        public static void CopyTo(
            Host Source,
            ref HostJSON Destination
            )
        {
            if (Source == null)
                return;

            if (Destination == null)
            {
                Destination = HostJSON.GetFrom(Source);
                return;
            }

            Destination.Name = Source.Name;
            Destination.Port = Source.Port;
            Destination.Encrypted = Source.Encrypted;
            Destination.TimeoutMS = Source.TimeoutMS;
            Destination.Enabled = Source.GetEnabledValueForMenu();
            Destination.JwtToken = Source.JwtToken;
            Destination.User = Source.User;
        }

        public void CopyTo(ref HostJSON Destination)
            => CopyTo(this, ref Destination)
            ;

        public static HostJSON ToJSON(Host Host)
            => HostJSON.GetFrom(Host)
            ;

        public HostJSON ToJSON()
            => ToJSON(this)
            ;

        public void Unbuild()
        {
            IsBuilt = false;
            ClearStatusCheckTimer(ref StatusCheckTimer);
            ClearBonesIDCacheTimer();
            ClearBonesIDCache();
        }

        public void Build(bool Ping = false)
        {
            IsBuilt = true;
            if (Ping)
            {
                _ = IsRunning;
                ClearReportsCache();
            }
            ClearBonesIDCache();
            SetUpBonesIDCacheTimer(delegate (object state)
            {
                if (state is List<string> bonesIDCache)
                {
                    ClearBonesIDCache(ref bonesIDCache);
                    BonesIDCache = bonesIDCache;
                }
            });
        }

        public int? GetTimeout()
            => TimeoutMS >= 0
            ? TimeoutMS
            : null
            ;

        public static string GetTimeoutString(int? Timeout)
            => Timeout is int timeout
            ? $"{timeout} ms"
            : $"\u00ec ms"
            ;

        public string GetTimeoutString()
            => GetTimeoutString(GetTimeout())
            ;

        public static string GetConnectionColor(ConnectionLevels ConnectionLevel)
        => ConnectionLevel switch
        {
            ConnectionLevels.Running => "green",
            ConnectionLevels.DownloadOnly => "yellow",
            ConnectionLevels.NotResponding => "red",
            ConnectionLevels.Disabled => "black",
            _ => "M",
        }
        ;

        public string GetConnectionColor()
            => GetConnectionColor(ConnectionLevel)
            ;

        public static string GetConnectionString(ConnectionLevels ConnectionLevel)
            => ConnectionLevel switch
            {
                ConnectionLevels.Running => "Running",
                ConnectionLevels.DownloadOnly => "Download Only",
                ConnectionLevels.NotResponding => "Not Responding",
                ConnectionLevels.Disabled => "Disabled",
                _ => "Error",
            }
            ;

        public string GetConnectionString()
            => GetConnectionString(ConnectionLevel)
            ;

        public static string GetConnectionSymbol(ConnectionLevels ConnectionLevel)
            => DF.Colored(GetConnectionColor(ConnectionLevel)) // DF ☼ | \u0017 ↨
            ;

        public string GetEnableDisableUIText()
        {
            string notColor = "K";
            string color = "W";

            string enabledText = "Enabled";
            string disabledText = "Disabled";

            if (Enabled)
            {
                enabledText = enabledText.Colored(color);
                disabledText = disabledText.Colored(notColor);
            }
            else
            {
                enabledText = enabledText.Colored(notColor);
                disabledText = disabledText.Colored(color);
            }
            return $"Toggle: {enabledText}/{disabledText}";
        }

        public static string TrimSlashes(string Path)
        {
            if (Path?.StartsWith('/') is true)
                Path = Path[1..];

            if (Path?.EndsWith('/') is true)
                Path = Path[..^1];

            return Path;
        }

        public static string SlashTrimmedSlashDelimitedAggregator(string Accumulator, string Next)
            => Utils.DelimitedNotNullAggregator(Accumulator, TrimSlashes(Next), "/")
            ;

        public static string CombineRoute(params string[] Routes)
            => Routes?.Aggregate("", SlashTrimmedSlashDelimitedAggregator)
            ;

        string CombineHostRoute(bool IncludeVersion, params string[] Route)
            => CombineRoute(GetHostNameWithProtocol(IncludeAPI: false), GetAPIVersionStub(IncludeVersion), CombineRoute(Route))
            ;

        string CombineHostRoute(params string[] Route)
            => CombineHostRoute(true, Route)
            ;

        public static string NameWithPort(string HostName, int? Port = null)
        {
            string nameWithPort = HostName ?? "MISSING_NAME";

            if (nameWithPort.EndsWith("/"))
                nameWithPort = nameWithPort[..^1];

            if (Port.HasValue)
                nameWithPort += $":{Port}";

            return nameWithPort;
        }

        public static string GetProtocol(
            string HostName = null,
            bool Encrypted = false,
            bool TrailingSlash = true,
            bool IncludeAPI = true,
            int? Version = null
            )
        {
            string protocol = Encrypted
                ? "https://"
                : "http://"
                ;

            string trailingSlash = TrailingSlash
                ? "/"
                : null
                ;

            string version = null;
            if (Version != null)
            {

                version = Version > 0
                    ? GetAPIVersionStub(IncludeAPI, Version)
                    : null
                    ;

                if (!TrailingSlash)
                    version = $" ({version ?? 0.ToString()})";
            }

            return $"{protocol}{TrimSlashes(HostName)}{trailingSlash}{version}";
        }

        public string GetHostNameWithProtocol(bool Encrypted, bool TrailingSlash = true, bool IncludeAPI = true)
            => GetProtocol(NameWithPort(Name, Port), Encrypted, TrailingSlash, IncludeAPI, Version > 0 ? Version : null)
            ;

        public string GetHostNameWithProtocol(bool TrailingSlash = true, bool IncludeAPI = true)
            => GetHostNameWithProtocol(Encrypted, TrailingSlash, IncludeAPI)
            ;

        public static string GetAPIVersionStub(bool IncludeAPI = true, int? Version = DEFAULT_VERSION)
            => IncludeAPI
            ? CombineRoute("api", Version != null ? $"v{Version}" : null)
            : null
            ;

        public string GetAPIVersionStub(bool IncludeVersion = true)
            => GetAPIVersionStub(true, IncludeVersion ? Version : null)
            ;

        public string FullDisplayName(bool IncludeSession = false)
            => $"{GetEnabledCheckbox()} "
            + $"{GetConnectionSymbol(ConnectionLevel)} " // \u000f ☼ | \u0017 ↨
            + GetHostNameWithProtocol()
            + (IncludeSession ? (HasSession ? " (Has Session)" : " (No Session)") : null)
            ;

        private static HttpWebRequest CreateWebRequest(
            string URI,
            string ContentType,
            WebMethods Method,
            int? Timeout = null,
            Action<StreamWriter> Proc = null
            )
        {
            if (!MainMenuBones.HasSeenMainMenu)
                return null;

            try
            {
                // throw new NotSupportedException("The URI prefix is not recognized");
                // the above is the error that linux users get.
                var httpReq = (HttpWebRequest)WebRequest.Create(URI);
                httpReq.ContentType = Route.ContentTypes.GetValue(ContentType) ?? ContentType;
                httpReq.Method = Method.ToString();

                if (Timeout.HasValue)
                    httpReq.Timeout = Timeout.GetValueOrDefault();

                if (Proc != null)
                {
                    using var streamWriter = new StreamWriter(httpReq.GetRequestStream());
                    Proc.Invoke(streamWriter);
                }
                return httpReq;
            }
            catch (Exception x)
            {
                if (MainMenuBones.AllowPromptAboutLinux
                    && (x is NotSupportedException
                        || x?.InnerException is NotSupportedException)
                    && (x.Message?.Contains("The URI prefix is not recognized") is true))
                    throw x;
            }
            return null;
        }

        private HttpWebRequest CreateWebRequest(
            Route Route,
            bool IncludeVersion,
            int? Timeout,
            bool RequireSession,
            Action<StreamWriter> Proc,
            out string URI,
            RouteParam[] RouteParams,
            RouteQuery RouteQuery,
            [CallerMemberName] string CallingMethod = ""
            )
        {
            URI = CombineHostRoute(IncludeVersion: IncludeVersion, Route.ParseValue(RouteParams, RouteQuery));

            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(Route), Route),
                    Debug.Arg(nameof(IncludeVersion), IncludeVersion),
                    Debug.Arg(nameof(Timeout), Timeout?.ToString() ?? "null"),
                    Debug.Arg(nameof(RequireSession), RequireSession),
                    Debug.Arg($"out {nameof(URI)}", URI),
                    Debug.Arg(nameof(RouteParams), (RouteParams?.Count())?.ToString() ?? "null"),
                    Debug.Arg(nameof(RouteQuery), (RouteQuery?.Count())?.ToString() ?? "null"),
                    Debug.Arg(nameof(CallingMethod), CallingMethod),
                });

            if (CreateWebRequest(
                URI: URI,
                ContentType: Route.ContentType,
                Method: Route.Method,
                Timeout: Timeout,
                Proc: Proc) is not HttpWebRequest httpReq)
                return null;

            try
            {
                if (RequireSession
                    && JwtToken.IsNullOrEmpty()
                    && GetSessionAsync().WaitResult() is string sessionToken)
                    JwtToken = sessionToken;

                if (!JwtToken.IsNullOrEmpty())
                    httpReq.Headers.Add(JWT_HEADER, JwtToken);
            }
            catch (Exception x)
            {
                Utils.Error($"Failed adding {nameof(JwtToken)} to {nameof(httpReq)}", x);
            }

            return httpReq;
        }

        private HttpWebRequest CreateWebRequest(
            Route Route,
            bool IncludeVersion,
            int? Timeout,
            out string URI,
            bool RequireSession = true,
            RouteParam[] RouteParams = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => CreateWebRequest(
                Route: Route,
                IncludeVersion: IncludeVersion,
                Timeout: Timeout,
                RequireSession: RequireSession,
                Proc: null,
                URI: out URI,
                RouteParams: RouteParams,
                RouteQuery: null,
                CallingMethod: CallingMethod)
            ;

        private HttpWebRequest CreateWebRequest(
            Route Route,
            Action<StreamWriter> Proc,
            out string URI,
            bool RequireSession,
            RouteParam[] RouteParams = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => CreateWebRequest(
                Route: Route,
                IncludeVersion: true,
                Timeout: GetTimeout(),
                RequireSession: RequireSession,
                Proc: Proc,
                URI: out URI,
                RouteParams: RouteParams,
                RouteQuery: null,
                CallingMethod: CallingMethod)
            ;

        private HttpWebRequest CreateWebRequest(
            Route Route,
            out string URI,
            bool RequireSession,
            RouteParam[] RouteParams = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => CreateWebRequest(
                Route: Route,
                RequireSession: RequireSession,
                Proc: null,
                URI: out URI,
                RouteParams: RouteParams,
                CallingMethod: CallingMethod)
            ;

        private HttpWebRequest CreateWebRequest(
            Route Route,
            Action<StreamWriter> Proc,
            out string URI,
            RouteParam[] RouteParams = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => CreateWebRequest(
                Route: Route,
                Proc: Proc,
                URI: out URI,
                RequireSession: true,
                RouteParams: RouteParams,
                CallingMethod: CallingMethod)
            ;

        private HttpWebRequest CreateWebRequest(
            Route Route,
            out string URI,
            RouteParam[] RouteParams = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => CreateWebRequest(
                Route: Route,
                Proc: null,
                URI: out URI,
                RouteParams: RouteParams,
                CallingMethod: CallingMethod)
            ;

        public bool HasPending(string BonesID)
            => !BonesID.IsNullOrEmpty()
            && PendingUploads?.ContainsKey(BonesID) is true
            ;

        public bool HasPending(SaveBonesInfo BonesInfo)
            => HasPending(BonesInfo?.ID)
            ;

        private void ClearPending(bool SkipFinalAttempt = true)
        {
            lock (_PendingUploadsLock)
            {
                using var pendingBonesIDs = ScopeDisposedList<string>.GetFromPoolFilledWith(PendingUploads.Keys);
                foreach (var pendingBonesID in pendingBonesIDs)
                {
                    if (PendingUploads.TryGetValue(pendingBonesID, out var pendingUpload))
                    {
                        if (SkipFinalAttempt)
                            pendingUpload.ForceDispose = true;

                        pendingUpload.Dispose();
                    }

                    PendingUploads.Remove(pendingBonesID);
                }
            }
        }

        [RegisterMethodForDebug(false)]
        private bool TryUpdateJwtToken(
            string Token,
            [CallerMemberName] string CallingMethod = ""
            )
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(Token), Token.GetNullString()),
                    Debug.Arg(nameof(JwtToken), JwtToken.GetNullString()),
                    Debug.Arg(nameof(CallingMethod), CallingMethod),
                });

            JwtToken = Token;

            if (Token == JWT_INVALID)
                JwtToken = null;

            return true;
        }

        private bool TryUpdateJwtToken(
            HttpWebResponse HttpRes,
            [CallerMemberName] string CallingMethod = ""
            )
        {
            if (HttpRes == null)
                return TryUpdateJwtToken(JWT_INVALID, CallingMethod);

            try
            {
                if (HttpRes?.Headers?.Get(JWT_HEADER) is string jwtToken
                    && !jwtToken.IsNullOrEmpty())
                    return TryUpdateJwtToken(jwtToken, CallingMethod);

                return true;
            }
            catch (Exception x)
            {
                Utils.Warn($"{CallingMethod} encountered issue updating {nameof(JwtToken)}", x);
            }
            return TryUpdateJwtToken(JWT_INVALID, CallingMethod);
        }

        private bool TryUpdateJwtToken(
            WebException x,
            bool InvalidUnless,
            [CallerMemberName] string CallingMethod = ""
            )
        {
            if (x?.Response is HttpWebResponse httpRes)
                return TryUpdateJwtToken(httpRes, CallingMethod);

            return InvalidUnless
                || TryUpdateJwtToken(JWT_INVALID, CallingMethod)
                ;
        }

        private bool TryUpdateJwtToken(
            WebException x,
            [CallerMemberName] string CallingMethod = ""
            )
            => TryUpdateJwtToken(
                x: x,
                InvalidUnless: true,
                CallingMethod: CallingMethod)
            ;

        private bool TryUpdateJwtToken(
            WebException x,
            Func<bool> InvalidUnless,
            [CallerMemberName] string CallingMethod = ""
            )
            => TryUpdateJwtToken(
                x: x,
                InvalidUnless: InvalidUnless?.Invoke() is true,
                CallingMethod: CallingMethod)
            ;

        private bool TryGetResultAndStatus(
            HttpWebRequest HttpReq,
            Route Route,
            string URI,
            Action<HttpStatusCode> StatusCodeCallback,
            Action<string> ResultCallback
            )
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(HttpReq), HttpReq.GetNullString()),
                    Debug.Arg(nameof(Route), Route.Value),
                    Debug.Arg(nameof(URI), URI),
                    Debug.Arg(nameof(StatusCodeCallback), StatusCodeCallback.GetNullString()),
                    Debug.Arg(nameof(ResultCallback), ResultCallback.GetNullString()),
                });
            try
            {
                Debug.Log(nameof(HttpReq.GetResponse), Indent: indent[2]);
                var httpRes = (HttpWebResponse)HttpReq.GetResponse();
                string result = null;
                Debug.Log(nameof(httpRes.GetResponseStream), Indent: indent[2]);
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    Debug.Log(nameof(streamReader.ReadToEnd), Indent: indent[2]);
                    result = streamReader.ReadToEnd();
                }
                Debug.Log(nameof(StatusCodeCallback), Indent: indent[2]);
                StatusCodeCallback?.Invoke(httpRes.StatusCode);
                Debug.Log(nameof(ResultCallback), Indent: indent[2]);
                ResultCallback?.Invoke(result);

                TryUpdateJwtToken(httpRes);

                Debug.CheckYeh("Finished!", Indent: indent[1]);
                return true;
            }
            catch (WebException x)
            {
                if (!HandleTimeoutWebException(x, URI, GetTimeout()))
                    throw new WebException(Route.Failed($"receiving", nameof(HttpWebResponse), URI), x, x.Status, x.Response);

                Route.ErrorFailed($"receiving", nameof(HttpWebResponse), URI, x);

                TryUpdateJwtToken(JWT_INVALID);
                return false;
            }
            catch (Exception x)
            {
                Route.ErrorFailed("receiving", nameof(HttpWebResponse), URI, x);
                TryUpdateJwtToken(JWT_INVALID);
            }
            Debug.CheckNah("Finished!", Indent: indent[1]);
            return false;
        }

        public T Handle403Exception<T>(
            WebException x,
            Func<T> Proc,
            Func<bool> InvalidJwtUnless = null,
            [CallerMemberName] string CallingMethod = "")
        {
            if (!CallingMethod.IsNullOrEmpty())
                CallingMethod += ".";

            CallingMethod += nameof(Handle403Exception);

            TryUpdateJwtToken(x, InvalidJwtUnless, CallingMethod: CallingMethod);

            return Proc != null
                ? Proc.Invoke()
                : default
                ;
        }

        #region Server Status

        public async Task<bool> GetServerStatusAsync(
            bool RethrowForLinuxPrompt = false,
            [CallerMemberName] string CallingMethod = ""
            )
        {
            if (!Enabled)
                return false;

            string methodName = nameof(GetServerStatusAsync);

            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(RethrowForLinuxPrompt), RethrowForLinuxPrompt),
                    Debug.Arg(nameof(CallingMethod), CallingMethod),
                });

            string uRI = null;
            HttpWebRequest httpReq = null;
            var route = Routes.Status;
            int? timeout = GetTimeout();
            if (timeout.HasValue)
                timeout = (int)(timeout.GetValueOrDefault() * 0.5);

            try
            {
                httpReq = CreateWebRequest(
                    Route: route,
                    IncludeVersion: false,
                    Timeout: timeout,
                    URI: out uRI,
                    RequireSession: false);
            }
            catch (Exception x)
            {
                if (RethrowForLinuxPrompt
                    && (x is NotSupportedException
                        || x?.InnerException is NotSupportedException)
                    && (x.Message?.Contains("The URI prefix is not recognized") is true))
                    throw x;

                route.ErrorFailed("creating", nameof(HttpWebRequest), uRI, x);
                return false;
            }

            if (httpReq == null)
                return false;

            try
            {
                var httpRes = (HttpWebResponse)httpReq.GetResponse();
                TryUpdateJwtToken(httpRes);
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    var result = await streamReader.ReadToEndAsync();
                    if (httpRes.StatusCode == HttpStatusCode.OK)
                    {
                        if (JObject.Parse(result) is JObject jObject
                            && jObject["status"].ToObject<string>() is string statusString)
                        {
                            bool isRunning = statusString == "Running";

                            if (!isRunning)
                                Utils.Warn($"{ToString()} returned status \"{statusString}\"");

                            Debug.Log($"return true", Indent: indent[2]);
                            return isRunning;
                        }
                        else
                            Utils.Warn($"{methodName} received unexpected data from {ToString()}" +
                                $" - {httpRes.StatusCode.DisplayString()} - {result}");
                    }
                    else
                        Utils.Warn($"{methodName} received unexpected status code from {ToString()}" +
                            $" - {httpRes.StatusCode.DisplayString()}");
                }
            }
            catch (WebException x)
            {
                if (!HandleTimeoutWebException(x, uRI, timeout))
                    throw new WebException(route.Failed($"receiving", nameof(HttpWebResponse), uRI), x, x.Status, x.Response);

                if (x.Is404Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.NotFound.DisplayString()} for {methodName} via route {uRI}");
                    return false;
                }
                if (x.Is403Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.Forbidden.DisplayString()} for {methodName} via route {uRI}");
                    return false;
                }

                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, null, $"{nameof(x.Status)}: {x.Status}");
            }
            catch (Exception x)
            {
                route.ErrorFailed("receiving", nameof(HttpWebResponse), uRI, x);
            }

            Debug.Log($"return false", Indent: indent[2]);
            return false;
        }

        public bool GetServerStatus(
            bool RethrowForLinuxPrompt = false,
            [CallerMemberName] string CallingMethod = ""
            )
            => GetServerStatusAsync(RethrowForLinuxPrompt, CallingMethod: CallingMethod).WaitResult()
            ;

        public async Task<bool> GetCanUpAsync(
            bool Retry = true,
            [CallerMemberName] string CallingMethod = ""
            )
        {
            if (!IsRunning
                || UserID == Guid.Empty)
                return false;

            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(Retry), Retry),
                    Debug.Arg(nameof(CallingMethod), CallingMethod),
                });

            string methodName = nameof(GetCanUpAsync);

            string uRI = null;
            HttpWebRequest httpReq = null;
            var route = Routes.CanUpload;
            try
            {
                httpReq = CreateWebRequest(
                    Route: route,
                    URI: out uRI,
                    RequireSession: false,
                    RouteParams: new RouteParam[]
                    {
                        new(nameof(UserID), UserID)
                    });
            }
            catch (Exception x)
            {
                route.ErrorFailed($"creating", nameof(HttpWebRequest), uRI, x);
                return false;
            }

            if (httpReq == null)
                return false;

            try
            {
                var httpRes = (HttpWebResponse)httpReq.GetResponse();
                TryUpdateJwtToken(httpRes);
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    var result = await streamReader.ReadToEndAsync();
                    if (httpRes.StatusCode == HttpStatusCode.OK)
                    {
                        if (JsonConvert.DeserializeObject<bool>(result) is bool parsedResult)
                            return parsedResult;
                        else
                            Utils.Warn($"{methodName} received unexpected data from {ToString()} - {httpRes.StatusCode.DisplayString()} - {result}");
                    }
                    else
                        Utils.Warn($"{methodName} received unexpected status code from {ToString()} - {httpRes.StatusCode.DisplayString()}");
                }
            }
            catch (WebException x)
            {
                if (!HandleTimeoutWebException(x, uRI, GetTimeout()))
                    throw new WebException(route.Failed($"receiving", nameof(HttpWebResponse), uRI), x, x.Status, x.Response);

                TryUpdateJwtToken(x, InvalidUnless: false, CallingMethod: CallingMethod);

                if (x.Is404Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.NotFound.DisplayString()} for {methodName} via route {uRI}");
                    return false;
                }
                if (x.Is403Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.Forbidden.DisplayString()} for {methodName} via route {uRI}");
                    return Retry && await Handle403Exception(x, async () => await GetCanUpAsync(Retry: false, CallingMethod: CallingMethod));
                }
                if (x.Is400Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.BadRequest.DisplayString()} for {methodName} via route {uRI}");
                    return false;
                }

                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, null, $"{nameof(x.Status)}: {x.Status}");
            }
            catch (Exception x)
            {
                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, x);
            }
            return false;
        }

        public bool GetCanUp(
            [CallerMemberName] string CallingMethod = ""
            )
            => GetCanUpAsync(CallingMethod: CallingMethod).WaitResult()
            ;

        #endregion
        #region User

        public async Task<string> AskWhatPasswordAsync(
            string Purpose,
            string Message,
            bool IncludeNote = true,
            bool ConfirmEntered = true,
            bool PushView = false
            )
        {
            using var title = TextBuilder.Get()
                .AppendColored("yellow", $"{Purpose} {OSSEOUS_ASH} User");

            using var message = TextBuilder.Get()
                .Append(Message);
            if (IncludeNote)
                message.AppendLine()
                .AppendLine().Append("Please note: default host behaviour does not typically require a password.");

            if (await UIUtils.AskStringAsync(
                    Message: message.ToString(),
                    Title: title.ToString(),
                    ReturnNullForEscape: true,
                    EscapeNonMarkupFormatting: false,
                    pushView: PushView
                ) is string passwordString)
            {
                if (passwordString == null)
                    return null;

                if (passwordString == string.Empty)
                {
                    message.Clear()
                        .Append("You have entered an empty password.")
                        .AppendLine()
                        .AppendLine().Append("Is this correct?")
                        .AppendLine().Append("Select \"cancel\" to cancel ").Append(Purpose.ToLower()).Append(", otherwise \"no\" to enter something else.");

                    var confirmEmpty = await Popup.NewPopupMessageAsync(
                        message: message.ToString(),
                        buttons: PopupMessage.YesNoCancelButton,
                        title: title.ToString(),
                        pushView: PushView);

                    using var indent = new Indent();
                    Debug.Log($"{nameof(confirmEmpty)}: {confirmEmpty.command}", Indent: indent[1]);

                    return confirmEmpty.command switch
                    {
                        "No" => await AskWhatPasswordAsync(Purpose, Message, IncludeNote, PushView: PushView),
                        "Yes" => string.Empty,
                        _ => null,
                    };
                }

                string confirmText = passwordString;
                bool isConsole = CapabilityManager.CurrentPlatformClassification() == CapabilityManager.PlatformClassification.Console;

                string typeToConfirmText = !isConsole
                    ? $"Type {confirmText.Colored("W")} to confirm."
                    : $"{confirmText.Colored("W")}"
                    ;

                string defaultValue = !isConsole
                    ? string.Empty
                    : null
                    ;

                if (!ConfirmEntered
                    || (await UIUtils.AskStringAsync(
                            Message: $"Is this correct?\n\n{typeToConfirmText}",
                            Title: title.ToString(),
                            Default: defaultValue,
                            pushView: PushView,
                            WantsSpecificPrompt: confirmText)
                        ) == confirmText)
                    return passwordString;
            }

            return null;
        }

        public async Task<bool> CheckRegisterUserAsync(
            string Password = null,
            bool UpdatePassword = false,
            bool TryGetSession = true,
            bool PushView = false,
            Action<HttpStatusCode> StatusCodeCallback = null,
            bool Retry = true,
            [CallerMemberName] string CallingMethod = ""
            )
        {
            if (!IsRunning
                || UserID == Guid.Empty)
                return false;

            string thisMethod = nameof(CheckRegisterUserAsync);

            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(Password), Password.GetNullString()),
                    Debug.Arg(nameof(UpdatePassword), UpdatePassword),
                    Debug.Arg(nameof(TryGetSession), TryGetSession),
                    Debug.Arg(nameof(PushView), PushView),
                    Debug.Arg(nameof(StatusCodeCallback), StatusCodeCallback.GetNullString()),
                    Debug.Arg(nameof(Retry), Retry),
                    Debug.Arg(nameof(CallingMethod), CallingMethod),
                });

            bool update = false;
            using (var existingUser = await GetUserAsync(CatchBadRequest: true, PushView: PushView))
            {
                if (existingUser != null)
                {
                    existingUser.CopyTo(ref User, SanitizePassword: true);
                    if (!UpdatePassword)
                    {
                        Debug.CheckYeh($"{CallingMethod} -> {thisMethod} found existing user", Indent: indent[2]);
                        return true;
                    }

                    Debug.YehNah($"{CallingMethod} -> {thisMethod} found existing user to update", Indent: indent[2]);
                    update = true;
                }
            }

            string uRI = null;
            HttpWebRequest httpReq = null;
            var route = !update ? Routes.NewUser : Routes.UpdateUserPassword;
            using var user = new User(Configuration.Instance, Password);
            try
            {
                Debug.Log($"{nameof(User)}:", Indent: indent[2]);
                Debug.LogJson(user, Indent: indent[2]);
                httpReq = CreateWebRequest(
                    Route: route,
                    Proc: async streamWriter => await streamWriter.WriteAsync(JsonConvert.SerializeObject(new { User = user })),
                    URI: out uRI,
                    RequireSession: false,
                    RouteParams: !update ? null : new RouteParam[] { new(nameof(UserID), UserID) });
            }
            catch (Exception x)
            {
                route.ErrorFailed($"creating", nameof(HttpWebRequest), uRI, x);
                return false;
            }

            if (httpReq == null)
            {
                Debug.CheckNah($"{nameof(httpReq)} is null, unable to {thisMethod}", Indent: indent[2]);
                return false;
            }

            try
            {
                var httpRes = (HttpWebResponse)httpReq.GetResponse();
                TryUpdateJwtToken(httpRes);
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    var result = await streamReader.ReadToEndAsync();
                    StatusCodeCallback?.Invoke(httpRes.StatusCode);
                    if (httpRes.StatusCode == HttpStatusCode.OK
                        || httpRes.StatusCode == HttpStatusCode.Created)
                    {
                        if (JsonConvert.DeserializeObject<User>(result) is User parsedResult)
                        {
                            parsedResult.CopyTo(ref User, SanitizePassword: true);
                            parsedResult.Dispose();

                            /*if (TryGetSession
                                && JwtToken == null
                                && await GetSessionAsync(PushView) is string sessionToken)
                                JwtToken = sessionToken;*/

                            Debug.CheckYeh($"{CallingMethod} -> {thisMethod} got {parsedResult.GetType().ToStringWithGenerics()} from {ToString()}", Indent: indent[2]);
                            return true;
                        }
                        else
                        {
                            Utils.Warn($"{CallingMethod} -> {thisMethod} received unexpected data from {ToString()}" +
                                $" - {httpRes.StatusCode.DisplayString()} - {result}");
                        }
                    }
                    else
                    {
                        Utils.Warn($"{CallingMethod} -> {thisMethod} received unexpected status code from {ToString()}" +
                            $" - {httpRes.StatusCode.DisplayString()}");
                    }
                }
            }
            catch (WebException x)
            {

                if (HandleTimeoutWebException(x, uRI, GetTimeout()))
                    return false;

                TryUpdateJwtToken(x, CallingMethod: CallingMethod);

                if (x.Is404Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.NotFound.DisplayString()} for {thisMethod} via route {uRI}");
                    return false;
                }
                if (x.Is403Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.Forbidden.DisplayString()} for {thisMethod} via route {uRI}");
                    return Retry && await Handle403Exception(x, async ()
                        => await CheckRegisterUserAsync(
                            Password: Password,
                            UpdatePassword: UpdatePassword,
                            TryGetSession: TryGetSession,
                            PushView: PushView,
                            StatusCodeCallback: StatusCodeCallback,
                            Retry: false,
                            CallingMethod: CallingMethod)
                        );
                }
                if (x.Is400Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.BadRequest.DisplayString()} for {thisMethod} via route {uRI}");
                    return false;
                }
                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, x);
            }
            catch (Exception x)
            {
                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, x);
            }
            finally
            {
                Debug.Log($"{CallingMethod} -> {thisMethod} Attempted to register User:", Indent: indent[2]);
                if (user != null)
                    Debug.LogJson(user, Indent: indent[2]);
                else
                    Debug.Log("none", Indent: indent[3]);
            }
            return false;
        }

        public async Task<User> GetUserAsync(
            bool CatchBadRequest = false,
            bool PushView = false,
            bool Retry = true
            )
        {
            if (!IsRunning
                || UserID == Guid.Empty)
                return null;

            string callingMethod = nameof(GetUserAsync);

            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(CatchBadRequest), CatchBadRequest),
                    Debug.Arg(nameof(PushView), PushView),
                    Debug.Arg(nameof(Retry), Retry),
                });

            if (JwtToken.IsNullOrEmpty())
            {
                if (await GetSessionAsync(PushView: PushView) is not string sessionToken)
                {
                    Debug.CheckNah($"Failed to get session token, unable to {callingMethod}", Indent: indent[2]);
                    return null;
                }

                JwtToken = sessionToken;
            }

            string uRI = null;
            HttpWebRequest httpReq = null;
            var route = Routes.User;
            try
            {
                httpReq = CreateWebRequest(route, out uRI, new RouteParam[] { new(nameof(UserID), UserID) });
            }
            catch (Exception x)
            {
                route.ErrorFailed("creating", nameof(HttpWebRequest), uRI, x);
                return null;
            }

            if (httpReq == null)
            {
                Debug.CheckNah($"{nameof(httpReq)} is null, unable to {callingMethod}", Indent: indent[2]);
                return null;
            }

            try
            {
                var httpRes = (HttpWebResponse)httpReq.GetResponse();
                TryUpdateJwtToken(httpRes);
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    var result = await streamReader.ReadToEndAsync();
                    if (httpRes.StatusCode == HttpStatusCode.OK)
                    {
                        if (JsonConvert.DeserializeObject<User>(result) is User parsedResult)
                        {
                            Debug.CheckYeh($"{callingMethod} got {parsedResult.GetType().ToStringWithGenerics()} from {ToString()}", Indent: indent[2]);
                            return parsedResult;
                        }
                        else
                        {
                            Utils.Warn($"{callingMethod} received unexpected data from {ToString()}" +
                                $" - {httpRes.StatusCode.DisplayString()} - {result}");
                        }
                    }
                    else
                    {
                        Utils.Warn($"{callingMethod} received unexpected status code from {ToString()}" +
                            $" - {httpRes.StatusCode.DisplayString()}");
                    }
                }
            }
            catch (WebException x)
            {
                if (HandleTimeoutWebException(x, uRI, GetTimeout()))
                    return null;

                TryUpdateJwtToken(x);

                if (x.Is404Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.NotFound.DisplayString()} for {callingMethod} via route {uRI}");
                    return null;
                }
                if (x.Is403Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.Forbidden.DisplayString()} for {callingMethod} via route {uRI}");
                    return Retry
                        ? await Handle403Exception(x, async () => await GetUserAsync(CatchBadRequest, PushView, Retry: false))
                        : default
                        ;
                }
                if (CatchBadRequest
                    && x.Is400Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.BadRequest.DisplayString()} for {callingMethod} via route {uRI}");
                    return null;
                }
                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, x);
            }
            catch (Exception x)
            {
                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, x);
            }
            return null;
        }

        public async Task<string> GetSessionAsync(bool PushView = false, bool Retry = true)
        {
            if (!IsRunning)
                return null;

            if (!JwtToken.IsNullOrEmpty())
                return JwtToken;

            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(PushView), PushView),
                    Debug.Arg(nameof(Retry), Retry),
                });

            Debug.Log(nameof(User), User.GetNullString(), Indent: indent[2]);

            var password = User?.Password
                ?? await AskWhatPasswordAsync(
                    Purpose: "Authenticate",
                    Message: $"Enter your password if you have one to authenticate with this host.",
                    IncludeNote: false,
                    ConfirmEntered: false,
                    PushView: PushView)
                ;

            string callingMethod = nameof(GetSessionAsync);

            Debug.YehNah($"have {nameof(password)}", password != null, Indent: indent[2]);
            if (password == null)
            {
                Utils.Warn($"{callingMethod} was not provided any credentials with which to authenticate {ToString()}.");
                return null;
            }

            string uRI = null;
            var route = Routes.GetSession;
            HttpWebRequest httpReq = null;
            try
            {
                httpReq = CreateWebRequest(
                    Route: route,
                    URI: out uRI,
                    RequireSession: false,
                    RouteParams: new RouteParam[]
                    {
                        new(nameof(UserID), UserID)
                    });

                httpReq.Headers.AppendWebHeader(HttpRequestHeader.Authorization, $"basic {password}");
            }
            catch (Exception x)
            {
                route.ErrorFailed($"creating", nameof(HttpWebRequest), uRI, x);
                return null;
            }

            if (httpReq == null)
                return null;

            try
            {
                var httpRes = (HttpWebResponse)httpReq.GetResponse();
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    Debug.Log(nameof(StreamReader), nameof(streamReader.ReadToEndAsync), Indent: indent[2]);
                    var result = await streamReader.ReadToEndAsync();
                    if (httpRes.StatusCode == HttpStatusCode.OK)
                    {
                        Debug.Log(nameof(httpRes.StatusCode), httpRes.StatusCode, Indent: indent[2]);
                        if (JObject.Parse(result) is JObject jObject)
                        {
                            Debug.Log(nameof(jObject), jObject.GetNullString(), Indent: indent[2]);
                            try
                            {
                                if (jObject["user"].ToObject<User>() is not User user)
                                {
                                    Utils.Warn($"{callingMethod} failed to deserialize {nameof(jObject)}[\"user\"] to {typeof(User)}");
                                    return null;
                                }
                                Debug.Log(nameof(user), user.GetNullString(), Indent: indent[2]);
                                if (user.ID != UserID)
                                {
                                    Utils.Warn($"{callingMethod} deserialized {typeof(User)} has incorrect ID:");
                                    Utils.Log($"{1.Indent()}{{{user.ID}}} - Got");
                                    Utils.Log($"{1.Indent()}{{{UserID}}} - Expected");
                                    return null;
                                }
                                Debug.CheckYeh($"ID Matches!", Indent: indent[2]);
                                user.CopyTo(ref User, SanitizePassword: true);
                                user.Dispose();
                            }
                            catch (Exception x)
                            {
                                Utils.Error($"{callingMethod} failed to deserialize {nameof(jObject)}[\"user\"] to {typeof(User)}", x);
                            }

                            try
                            {
                                if (jObject["token"].ToString() is not string token)
                                {
                                    Utils.Warn($"{callingMethod} failed to deserialize {nameof(jObject)}[\"token\"] to {typeof(User)}");
                                    return null;
                                }
                                return token;
                            }
                            catch (Exception x)
                            {
                                Utils.Error($"{callingMethod} failed to deserialize {nameof(jObject)}[\"token\"] to {typeof(User)}", x);
                            }
                        }
                        else
                        {
                            Utils.Warn($"{callingMethod} received unexpected data from {ToString()}" +
                                $" - {httpRes.StatusCode.DisplayString()} - {result}");
                        }
                    }
                    else
                    {
                        Utils.Warn($"{callingMethod} received unexpected status code from {ToString()}" +
                            $" - {httpRes.StatusCode.DisplayString()}");
                    }
                }
            }
            catch (WebException x)
            {
                if (HandleTimeoutWebException(x, uRI, GetTimeout()))
                    return null;

                bool updatedToken = TryUpdateJwtToken(x, x.Is403Exception());

                if (x.Is404Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.NotFound.DisplayString()} for {callingMethod} via route {uRI}");
                    return null;
                }
                if (x.Is403Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.Forbidden.DisplayString()} for {callingMethod} via route {uRI}");
                    return Retry
                        ? await Handle403Exception(
                            x: x, 
                            Proc: async () => await GetSessionAsync(PushView, Retry: false),
                            InvalidJwtUnless: () => updatedToken)
                        : default
                        ;
                }
                if (x.Is400Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.BadRequest.DisplayString()} for {callingMethod} via route {uRI}");
                    return null;
                }
                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, x);
            }
            catch (Exception x)
            {
                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, x);
            }
            return null;
        }

        public async Task<bool> UpdateUserHandleAsync(bool Retry = true)
        {
            if (!IsRunning
                || UserID == Guid.Empty
                || !await CheckRegisterUserAsync())
                return false;

            string uRI = null;
            HttpWebRequest httpReq = null;
            var route = Routes.UpdateUserHandle;
            try
            {
                User?.Dispose();
                User = new User(Configuration.Instance);
                httpReq = CreateWebRequest(
                    Route: route,
                    Proc: async delegate (StreamWriter streamWriter)
                    {
                        await streamWriter.WriteAsync(JsonConvert.SerializeObject(new { User }));
                    },
                    URI: out uRI,
                    RouteParams: new RouteParam[]
                    { 
                        new(nameof(UserID), UserID)
                    });

                using var title = TextBuilder.Get()
                    .AppendColored("yellow", $"Update {OSSEOUS_ASH} Handle");

                using var message = TextBuilder.Get()
                    .Append("The host you're updating your handle with may require a password. If you know for sure you have one, please enter it now.");

                if (await UIUtils.AskStringAsync(
                    Message: message.ToString(),
                    Title: title.ToString(),
                    ReturnNullForEscape: true,
                    EscapeNonMarkupFormatting: false) is string passwordString
                    && !passwordString.IsNullOrEmpty())
                    httpReq.Headers.AppendWebHeader(HttpRequestHeader.Authorization, $"basic {passwordString}");
            }
            catch (Exception x)
            {
                route.ErrorFailed($"creating", nameof(HttpWebRequest), uRI, x);
                return false;
            }

            if (httpReq == null)
                return false;

            try
            {
                var httpRes = (HttpWebResponse)httpReq.GetResponse();
                TryUpdateJwtToken(httpRes);
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    var result = streamReader.ReadToEnd();
                    if (httpRes.StatusCode == HttpStatusCode.OK
                        && JsonConvert.DeserializeObject<bool>(result) is bool parsedResult
                        && parsedResult)
                    {
                        return parsedResult;
                    }
                    else
                        Utils.Warn($"{nameof(UpdateUserHandleAsync)} got no status from {ToString()}" +
                            $" - {httpRes.StatusCode.DisplayString()}");
                }
            }
            catch (WebException x)
            {
                TryUpdateJwtToken(x);

                if (HandleTimeoutWebException(x, uRI, GetTimeout()))
                    return false;

                if (x.Is404Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.NotFound.DisplayString()} for {nameof(UpdateUserHandleAsync)} via route {uRI}");
                    return false;
                }
                if (x.Is403Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.Forbidden.DisplayString()} for {nameof(UpdateUserHandleAsync)} via route {uRI}");
                    return Retry && await Handle403Exception(x, async () => await UpdateUserHandleAsync(Retry: false));
                }
                if (x.Is400Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.BadRequest.DisplayString()} for {nameof(UpdateUserHandleAsync)} via route {uRI}");
                    return false;
                }
                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, x);
            }
            catch (Exception x)
            {
                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, x);
            }
            return false;
        }

        #endregion
        #region Post Bones Report

        public async Task<bool> PostBonesReport(Report Report, bool ClearReportsCache = true)
        {
            if (!IsRunning
                || Report == null
                || Report.BonesID.IsNullOrEmpty()
                || !await CheckRegisterUserAsync())
                return false;

            string uRI = null;
            HttpWebRequest httpReq = null;
            var route = Routes.NewReport;
            try
            {
                httpReq = CreateWebRequest(
                    Route: route,
                    Proc: async delegate (StreamWriter streamWriter)
                    {
                        await streamWriter.WriteAsync(JsonConvert.SerializeObject(Report));
                    },
                    URI: out uRI);
            }
            catch (Exception x)
            {
                route.ErrorFailed($"creating", nameof(HttpWebRequest), uRI, x);
            }

            if (httpReq == null)
                return false;

            try
            {
                var httpRes = (HttpWebResponse)await httpReq.GetResponseAsync();
                TryUpdateJwtToken(httpRes);
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    var result = await streamReader.ReadToEndAsync();
                    if (httpRes.StatusCode == HttpStatusCode.Created)
                    {
                        if (JObject.Parse(result) is JObject jObject
                            && jObject["success"].ToObject<bool>() is bool success)
                        {
                            Utils.Info($"Successfully reported {Report.BonesID} on server at \"{ToString()}\"" +
                                $" - {httpRes.StatusCode} ({(int)httpRes.StatusCode})");

                            if (ClearReportsCache)
                                this.ClearReportsCache();

                            return success;
                        }
                    }
                    else
                    {
                        Utils.Warn($"{nameof(PostBonesReport)} received response from server at \"{ToString()}\": {httpRes.StatusCode} ({(int)httpRes.StatusCode}) " +
                            $"instead of expected {HttpStatusCode.Created} ({(int)HttpStatusCode.Created})");
                    }
                }
            }
            catch (WebException x)
            {
                if (!HandleTimeoutWebException(x, uRI, GetTimeout()))
                    throw new WebException(route.Failed($"receiving", nameof(HttpWebResponse), uRI), x, x.Status, x.Response);

                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, x);
                return false;
            }
            catch (Exception x)
            {
                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, x);
                return false;
            }
            return false;
        }

        #endregion
        #region Check Bones Report

        public async Task<bool> GetBonesReportBlockedCheck(string BonesID, bool Retry = true)
        {
            if (!IsRunning
                || BonesID.IsNullOrEmpty()
                || UserID.IsEmptyOrDefault()
                || !await CheckRegisterUserAsync())
                return false;

            string uRI = null;
            HttpWebRequest httpReq = null;
            var route = Routes.Reported;
            try
            {
                httpReq = CreateWebRequest(route, out uRI, new RouteParam[] { new(nameof(BonesID), BonesID), new(nameof(UserID), UserID) });
            }
            catch (Exception x)
            {
                route.ErrorFailed($"creating", nameof(HttpWebRequest), uRI, x);
            }

            if (httpReq == null)
                return false;

            try
            {
                var httpRes = (HttpWebResponse)await httpReq.GetResponseAsync();
                TryUpdateJwtToken(httpRes);
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    var result = await streamReader.ReadToEndAsync();
                    if (httpRes.StatusCode == HttpStatusCode.OK)
                    {
                        if (JObject.Parse(result) is JObject jObject
                            && jObject["success"].ToObject<bool>() is bool success
                            && jObject["blocked"].ToObject<bool>() is bool blocked)
                        {
                            int reportCount = jObject["reports"]?.ToObject<int>() ?? 0;
                            Utils.Info($"{BonesID} has {reportCount.Things(nameof(OsseousAsh.Report))} from {UserID} on server at \"{ToString()}\", " +
                                $"at least 1 indicating {nameof(blocked)}" +
                                $" - {httpRes.StatusCode.DisplayString()}");

                            return blocked;
                        }
                    }
                    else
                    {
                        Utils.Warn($"{nameof(GetBonesReportBlockedCheck)} received response from server at \"{ToString()}\": {httpRes.StatusCode.DisplayString()}");
                    }
                }
            }
            catch (WebException x)
            {
                if (!HandleTimeoutWebException(x, uRI, GetTimeout()))
                    throw new WebException(route.Failed($"receiving", nameof(HttpWebResponse), uRI), x, x.Status, x.Response);

                TryUpdateJwtToken(x);

                if (x.Is403Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.Forbidden.DisplayString()} for {nameof(GetBonesReportBlockedCheck)} via route {uRI}");
                    return Retry && await Handle403Exception(x, async () => await GetBonesReportBlockedCheck(BonesID, Retry: false))
                        ;
                }

                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, x);
            }
            catch (Exception x)
            {
                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, x);
            }
            return false;
        }

        public IEnumerable<Report> GetBonesReports()
        {
            //Utils.Log($"{1.Indent()}{nameof(GetBonesReports)}");
            if (!IsRunning)
                return null;

            if (!CheckRegisterUserAsync().WaitResult())
                return null;

            string uRI = null;
            HttpWebRequest httpReq = null;
            var route = Routes.UserReports;
            try
            {
                httpReq = CreateWebRequest(route, out uRI, new RouteParam[] { new(nameof(UserID), UserID) });
            }
            catch (Exception x)
            {
                route.ErrorFailed("creating", nameof(HttpWebRequest), uRI, x);
            }

            if (httpReq == null)
                return null;

            try
            {
                var httpRes = (HttpWebResponse)httpReq.GetResponse();
                TryUpdateJwtToken(httpRes);
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    var result = streamReader.ReadToEnd();
                    if (httpRes.StatusCode == HttpStatusCode.OK)
                    {
                        try
                        {
                            var reports = new List<Report>();
                            if (JObject.Parse(result) is JObject jObject)
                            {
                                if (jObject["success"].ToObject<bool>() is bool success
                                    && jObject["data"] is JToken data)
                                {
                                    int counter = 0;
                                    while (true)
                                    {
                                        try
                                        {
                                            if (data?[counter++]?.ToObject<Report>() is Report report)
                                            {
                                                if (report.UserID == UserID)
                                                    reports.Add(report);
                                            }
                                            else
                                                break;
                                        }
                                        catch (ArgumentOutOfRangeException)
                                        {
                                            break;
                                        }
                                        catch (Exception x)
                                        {
                                            Utils.Error($"Deserializing {nameof(GetBonesReports)} response into {nameof(IEnumerable<Report>)}", x);
                                            break;
                                        }
                                    }
                                    Utils.Info($"Found {reports.Count.Things(nameof(OsseousAsh.Report))} by player {{{UserID}}} on server at {ToString()}" +
                                        $" - {httpRes.StatusCode.DisplayString()}");

                                    return reports;
                                }
                                else
                                {
                                    if (jObject.ToObject<Report[]>() is Report[] reportsArray)
                                    {
                                        reports.AddRange(reportsArray);

                                        Utils.Info($"Found {reports.Count.Things(nameof(OsseousAsh.Report))} by player {{{UserID}}} on server at {ToString()}" +
                                            $" - {httpRes.StatusCode.DisplayString()}");
                                        return reports;
                                    }
                                }
                            }
                            else
                            if (JsonConvert.DeserializeObject<Report[]>(result) is Report[] reportsArray)
                            {
                                reports.AddRange(reportsArray);

                                Utils.Info($"Found {reports.Count.Things(nameof(OsseousAsh.Report))} by player {{{UserID}}} on server at {ToString()}" +
                                    $" - {httpRes.StatusCode.DisplayString()}");
                                return reports;
                            }
                        }
                        catch (Exception x)
                        {
                            Utils.Error($"Reading {nameof(GetBonesReports)} response", x);
                            return null;
                        }
                    }
                    else
                    if (httpRes.StatusCode > HttpStatusCode.NoContent
                        || httpRes.StatusCode < HttpStatusCode.OK)
                    {
                        Utils.Warn($"{nameof(GetBonesReports)} received response from server at \"{ToString()}\": {httpRes.StatusCode.DisplayString()}");
                    }
                }
            }
            catch (WebException x)
            {
                if (!HandleTimeoutWebException(x, uRI, GetTimeout()))
                    throw new WebException(route.Failed($"receiving", nameof(HttpWebResponse), uRI), x, x.Status, x.Response);

                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, x);
            }
            catch (Exception x)
            {
                route.ErrorFailed("receiving", nameof(HttpWebResponse), uRI, x);
            }
            return Enumerable.Empty<Report>();
        }

        /*public async Task<IEnumerable<string>> GetBonesReportsForUser()
        {
            if (!Enabled
                || !IsRunning
                || (Config?.ID ?? Guid.Empty).IsEmptyOrDefault())
                return Enumerable.Empty<string>();

            string uRI = BonesReportUserReportsRoute(Config.ID);

            HttpWebRequest httpReq = null;
            int? timeout = GetTimeout();
            try
            {
                httpReq = CreateGetJSON(uRI, timeout);
            }
            catch (Exception x)
            {
                Utils.Error($"Creating GET HttpWebRequest for {uRI}", x);
            }

            try
            {
                var httpRes = (HttpWebResponse)httpReq.GetResponse();
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    var result = await streamReader.ReadToEndAsync();
                    if (httpRes.StatusCode == HttpStatusCode.OK)
                    {
                        if (JObject.Parse(result) is JObject jObject
                            && jObject["success"].ToObject<bool>() is bool success
                            && jObject["blocked"].ToObject<bool>() is bool blocked)
                        {
                            int reportCount = jObject["reports"]?.ToObject<int>() ?? 0;
                            Utils.Info($"{OAID} has {reportCount.Things(nameof(OsseousAsh.Report))} from {Config.ID} on server at \"{ToString()}\", " +
                                $"at least 1 indicating {nameof(blocked)}" +
                                $" - {httpRes.StatusCode} ({(int)httpRes.StatusCode})");

                            return blocked;
                        }
                    }
                    else
                    {
                        Utils.Warn($"{nameof(GetBonesReportBlockedCheck)} received response from server at \"{ToString()}\": {httpRes.StatusCode} ({(int)httpRes.StatusCode})");
                    }
                }
            }
            catch (WebException x)
            {
                if (!HandleTimeoutWebException(x, uRI, timeout))
                    throw new WebException($"Failed receiving GET response for {uRI}", x, x.Status, x.Response);

                return false;
            }
            catch (Exception x)
            {
                Utils.Error($"Failed receiving GET response for {uRI}", x);
                return false;
            }
            return false;
        }*/

        #endregion

        public bool SameAs(Host Other, bool IgnoreDisabled = false)
            => Other is not null
            && Name == Other.Name
            && Port == Other.Port
            && Encrypted == Other.Encrypted
            && TimeoutMS == Other.TimeoutMS
            && JwtToken == Other.JwtToken
            // && AuthToken == Other.AuthToken
            && (IgnoreDisabled
                || GetEnabledValueForMenu() == Other.GetEnabledValueForMenu())
            ;

        public override string ToString()
            => $"{GetHostNameWithProtocol(TrailingSlash: true)}"
            ;

        public override bool Equals(object obj)
            => obj is Host hostObj
            ? Equals(hostObj)
            : Equals(this, obj)
            ;

        public override int GetHashCode()
            => Name.GetHashCode()
            ^ (Port?.GetHashCode() ?? 0)
            ^ Encrypted.GetHashCode()
            ^ Enabled.GetHashCode()
            ;

        public bool Equals(Host other)
            => SameAs(other)
            ;

        public static Task<bool> FlipEncryptedAsync(Host Host)
            => Task.Run(() => (Host.Encrypted = !Host.Encrypted) || true) // always true, but flip it first.
            ;

        public static Task<bool> FlipEnabledAsync(Host Host)
            => Task.Run(delegate ()
            {
                if (Host.WrittenEnabled.HasValue)
                {
                    if (Host.WrittenEnabled.GetValueOrDefault())
                        Host.WrittenEnabled = null;
                    else
                        Host.WrittenEnabled = !Host.WrittenEnabled.GetValueOrDefault();

                    return true;
                }
                return (Host.Enabled = !Host.Enabled) || true; // always true, but flip it first.
            })
            ;

        #region Option Handling

        public static async Task ManageHostsOptionButtonWithSelectionAsync(
            Predicate<PickOptionData<HostLocationPair, Task<UIUtils.CascadableResult>>> SelectImmediately
            )
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(SelectImmediately), SelectImmediately.GetNullString()),
                });

            using var options = new CascadablePickOptionDataSetAsync<HostLocationPair>();
            var result = UIUtils.CascadableResult.Continue;
            HostLocationPair newHostLocationPair = null;
            int defaultSelection = 0;
            do
            {
                options.ClearItems(Dispose: true);
                newHostLocationPair?.Dispose();
                newHostLocationPair = new();

                options.Add(new CascadablePickOptionDataAsync<HostLocationPair>
                {
                    Element = newHostLocationPair,
                    Text = "new host",
                    Icon = new Renderable(
                        Tile: "UI/sw_newchar.bmp",
                        ColorString: "&W",
                        TileColor: "&W",
                        DetailColor: 'y'),
                    Hotkey = 'n',
                    Callback = PerformNewHostAsync,
                });

                int offset = options.Count;
                using var exludeHotkeys = ScopeDisposedList<char>.GetFromPoolFilledWith(options.GetHotkeys());

                // ReadHostsTo(ref _Hosts);
                Debug.Log($"{nameof(ServerUtils.AllHostsWithLocation)}", Indent: indent[2]);
                using var hostLocationPairs = ScopeDisposedList<HostLocationPair>.GetFromPoolFilledWith(ServerUtils.AllHostsWithLocation());
                foreach (var hostLocationPair in hostLocationPairs)
                {
                    try
                    {
                        Debug.Log($"Pair: {hostLocationPair}", Indent: indent[3]);
                        if (!hostLocationPair.IsValid())
                        {
                            Utils.Warn($"{nameof(ManageHostsOptionButtonWithSelectionAsync)} got invalid {nameof(hostLocationPair)}: {hostLocationPair}");
                            continue;
                        }
                        var host = hostLocationPair.Host;
                        var locationData = hostLocationPair.FileLocationData;
                        options.Add(new CascadablePickOptionDataAsync<HostLocationPair>
                        {
                            Element = hostLocationPair,
                            Text = $"{locationData.Tag()} {host.FullDisplayName(IncludeSession: true)}",
                            Icon = new Renderable(
                                Tile: "Mutations/gas_generation.bmp",
                                ColorString: "&K",
                                TileColor: "&K",
                                DetailColor: FileLocationData.GetFileLocationDataTypeColor(locationData.Type)[0]),
                            Hotkey = options.GetHotkeys().GetNextHotKey(Excluding: exludeHotkeys),
                            Callback = async delegate (HostLocationPair p)
                            {
                                var hostSet = ServerUtils.Hosts.FirstOrDefault(hs => hs.LocationData?.SameAs(p.FileLocationData) is true);
                                var host = p.Host;
                                return await AskDoWhatWithHostAsync(new(hostSet, host));
                            }
                        });
                    }
                    catch (Exception x)
                    {
                        Utils.Warn($"{nameof(ManageHostsOptionButtonWithSelectionAsync)} failed to add {nameof(hostLocationPair)}: \"{hostLocationPair}\" to {nameof(options)}", x);
                    }
                }

                if (SelectImmediately != null)
                {
                    Debug.Log($"{nameof(SelectImmediately)} not null", Indent: indent[3]);
                    if (options.FirstOrDefault(SelectImmediately.Invoke) is CascadablePickOptionDataAsync<HostSet.HostLocationPair> selectedImmediately)
                    {
                        if (selectedImmediately.Callback?.Invoke(selectedImmediately?.Element) is Task<UIUtils.CascadableResult> resultTask)
                            result = await UIUtils.ShowEscancellepedAsync(selectedImmediately, resultTask);
                    }
                    SelectImmediately = null;
                }
                else
                {
                    Debug.Log($"{nameof(SelectImmediately)} is null", Indent: indent[3]);

                    result = await UIUtils.PerformPickOptionAsync(
                        OptionDataSet: options,
                        Title: $"Manage {OSSEOUS_ASH} Host".Colored("yellow"),
                        Intro: $"Use the options below to manage the hosts to/from which you'd like to upload/download bones files.",
                        IntroIcon: Configuration.BlackAshCloudIcon,
                        DefaultSelected: defaultSelection,
                        LastSelectedCallback: c => defaultSelection = Math.Clamp(c, 0, options.Count - 1));
                }

                if (newHostLocationPair?.IsValid() is false)
                {
                    Debug.Log($"!{nameof(newHostLocationPair)}.{nameof(newHostLocationPair.IsValid)}; {nameof(Dispose)}", Indent: indent[2]);
                    newHostLocationPair.Dispose();
                }
            }
            while (result.IsContinue());

            Debug.Log($"foreach hostCollection in ServerUtils.Hosts", Indent: indent[2]);
            foreach (var hostSet in ServerUtils.Hosts)
            {
                Debug.Log($"Write: {hostSet.LocationData}", Indent: indent[3]);
                hostSet.Write();
            }

            Debug.CheckYeh($"{nameof(ManageHostsOptionButtonWithSelectionAsync)} Finished", Indent: indent[2]);
        }

        private static async Task<UIUtils.CascadableResult> PerformNewHostAsync(HostLocationPair HostConfig)
        {
            if ((await AskHostLocationAsync()) is not FileLocationData chosenLocation)
                return UIUtils.CascadableResult.CancelSilent;

            HostConfig.FileLocationData = chosenLocation;

            var sB = Event.NewStringBuilder();
            using var options = new CascadablePickOptionDataSetAsync<HostLocationPair>(HostConfig);
            var result = UIUtils.CascadableResult.Continue;
            int defaultSelection = 0;
            do
            {
                sB.Clear();
                options.ClearItems();

                sB.Append($"Which setup method would you like to use?")
                    .AppendLine()
                    .AppendLine().AppendColored("Y", "Basic").Append(" will allow you to enter the address and will attempt to parse the bulk of a config file from it, asking some follow up questions for details it can't parse.")
                    .AppendLine()
                    .AppendLine().AppendColored("W", "Advanced").Append(" will let you individually control each element of the eventual config.")
                    .AppendLineEnd();

                options.Add(new CascadablePickOptionDataAsync<HostSet.HostLocationPair>
                {
                    Text = "Basic Setup".Colored("Y"),
                    Icon = Configuration.DownloadIcon,
                    Hotkey = 'b',
                    Callback = PerformBasicNewHostAsync,
                });
                options.Add(new CascadablePickOptionDataAsync<HostSet.HostLocationPair>
                {
                    Text = "Advanced Setup".Colored("W"),
                    Icon = Configuration.UploadIcon,
                    Hotkey = 'a',
                    Callback = PerformAdvancedNewHostAsync,
                });

                result = await UIUtils.PerformPickOptionAsync(
                    OptionDataSet: options,
                    Title: $"New {OSSEOUS_ASH} Host".Colored("yellow"),
                    Intro: $"Which setup method would you like to use?\n\nBasic will allow you to enter the address and will attempt to parse the bulk of a config file from it.\n\nAdvanced will let you individually control each element of the eventual config.",
                    IntroIcon: Configuration.BlackAshCloudIcon,
                    DefaultSelected: defaultSelection,
                    LastSelectedCallback: c => defaultSelection = Math.Clamp(c, 0, options.Count - 1));
            }
            while (result.IsContinue());

            return result;
        }

        private static async Task<UIUtils.CascadableResult> PerformBasicNewHostAsync(HostLocationPair Element)
        {
            bool? confirmed = null;
            do
            {
                try
                {
                    string entered = await AskFullHostNameAsync(Element.FileLocationData);

                    int? timeout = null;
                    if (entered != null)
                        timeout = await AskHostTimeoutAsync(null);

                    int? maxAttempts = null;
                    if (entered != null
                        && timeout.HasValue)
                        maxAttempts = await AskHostMaxUpAttemptsAsync(null);

                    if (!entered.IsNullOrEmpty()
                        && timeout.HasValue
                        && maxAttempts.HasValue
                        && TryParse(entered, out Element.Host))
                    {
                        Element.Host.TimeoutMS = timeout ?? DEFAULT_TIMEOUT;
                        Element.Host.MaxUploadAttempts = maxAttempts ?? DEFAULT_MAX_UP_ATTEMPTS;

                        if (Element.Host.Version < 0)
                        {
                            Element.Host.Version = (await AskHostVersionAsync(null)) ?? DEFAULT_VERSION;
                        }
                    }

                    confirmed = await ConfirmParsedHost(Element.Host);

                    if (!confirmed.HasValue)
                    {
                        Element.Host.OnDispose(DisposePending: true);
                        break;
                    }

                    if (Element.Host == null)
                        break;

                    if (confirmed.GetValueOrDefault())
                    {
                        if (ServerUtils.Hosts.FirstOrDefault(s => s.LocationData?.SameAs(Element.FileLocationData) is true) is not HostSet hostSet)
                            hostSet = new HostSet(Element.FileLocationData);

                        hostSet.WriteAddHost(Element.Host);
                        if (await Element.Host.AskWhatPasswordAsync(
                            Purpose: "Register",
                            Message: "This is your first time using this host after setting it up. If you would like to set a password for use with this host, please enter it now.",
                            IncludeNote: true) is string newPassword)
                            await Element.Host.CheckRegisterUserAsync(newPassword, true);
                        break;
                    }
                    Element.Host.OnDispose(DisposePending: true);
                }
                finally
                {
                    Element.Dispose();
                }
            }
            while (true);

            return confirmed.ToCascadableResult(Silent: true);
        }

        private static async Task<UIUtils.CascadableResult> PerformAdvancedNewHostAsync(HostLocationPair Element)
        {
            await Popup.ShowAsync("{{W|Advanced}} is not currently available.");
            return UIUtils.CascadableResult.Continue;
        }

        private static async Task<FileLocationData> AskHostLocationAsync()
        {
            using var osseousAshFilePaths = ScopeDisposedList<FileLocationData>.GetFromPoolFilledWith(Configuration.GetOsseousAshFileLocationData(Ensure: true));
            using var options = new PickOptionDataSetAsync<FileLocationData, FileLocationData>();

            try
            {
                foreach (var fileLocationData in osseousAshFilePaths)
                {
                    options.Add(new PickOptionDataAsync<FileLocationData, FileLocationData>
                    {
                        Element = fileLocationData,
                        Text = fileLocationData.TaggedDisplayName(),
                        Hotkey = fileLocationData.Type.ToString().ToLower()[0],
                        Callback = fLD => Task.Run(() => fLD),
                    });
                }

                if (options.Count == 1)
                    return await options[0].Invoke();

                return await UIUtils.PerformPickOptionAsync(
                    OptionDataSet: options,
                    Title: $"New {OSSEOUS_ASH} Host".Colored("yellow"),
                    Intro: $"Which location would you like to record your new host?\n\n" +
                        $"\u0007 [{FileLocationData.LocalTypeString}] only exists on this device.\n" +
                        $"\u0007 [{FileLocationData.SyncedTypeString}] will be synced by the platform managing the game's installation (if there is one).\n\n",
                    IntroIcon: Configuration.BlackAshCloudIcon);
            }
            finally
            {
                options.ClearItems(Dispose: true);
            }
        }

        private static async Task<string> AskFullHostNameAsync(FileLocationData ChosenLocation)
        {
            if (ChosenLocation == null)
                return null;

            using var title = TextBuilder.Get()
                .AppendColored("yellow", $"New {OSSEOUS_ASH} Host");

            using var message = TextBuilder.Get()
                .Append("Adding to location:")
                .AppendLine().Append(ChosenLocation.Tag()).Append(" ")
                .Append(ChosenLocation.SanitizeForDisplay())
                .AppendLine().AppendLine();

            message.Append($"Enter the full host name of the host you'd like to add, including the protocol and, if applicable, the port number.")
                .AppendLine().AppendLine();
            message.Append("Examples:")
                .AppendLine().Append("https://osseousash.cloud/")
                .AppendLine().Append("http://localhost:8000/api/")
                .AppendLine().Append("http://192.168.0.25:8080/api/v1/")
                .AppendLine().AppendLine();
            message.Append("You'll be asked to confirm the parsed result.");

            return await UIUtils.AskStringAsync(
                Message: message.ToString(),
                Title: title.ToString(),
                Default: "",
                ReturnNullForEscape: true,
                AllowColorize: false);
        }

        private static async Task<int?> AskHostTimeoutAsync(string PrependMessage)
        {
            using var title = TextBuilder.Get()
                .AppendColored("yellow", $"New {OSSEOUS_ASH} Host");

            using var message = TextBuilder.Get();
            if (!PrependMessage.IsNullOrEmpty())
                message.Append(PrependMessage)
                    .AppendLine().AppendLine();

            message.Append($"Enter the amount of time in milliseconds (-1 for unlimited) to wait before cancelling most requests to this host.")
                .AppendLine().AppendLine();
            message.Append("You can change/update this later if necessary.");

            return await UIUtils.AskNumberAsync(
                Message: message.ToString(),
                Title: title.ToString(),
                Start: DefaultHost.TimeoutMS,
                Min: -1);
        }

        private static async Task<int?> AskHostMaxUpAttemptsAsync(string PrependMessage)
        {
            using var title = TextBuilder.Get()
                .AppendColored("yellow", $"New {OSSEOUS_ASH} Host");

            using var message = TextBuilder.Get();
            if (!PrependMessage.IsNullOrEmpty())
                message.Append(PrependMessage)
                    .AppendLine().AppendLine();

            message.Append($"Enter the maximum number of times this host should attempt to upload a bones file (including the initial attempt).")
                .AppendLine().Append("This refers specifically to the json/info component of a bones file. A failed .sav.gz upload will re-attempt until the 3 minute window has passed.")
                .AppendLine()
                .AppendLine().Append("You can change/update this later if necessary.");

            return await UIUtils.AskNumberAsync(
                Message: message.ToString(),
                Title: title.ToString(),
                Start: DefaultHost.MaxUploadAttempts,
                Min: 1);
        }

        private static async Task<int?> AskHostVersionAsync(string PrependMessage)
        {
            using var title = TextBuilder.Get()
                .AppendColored("yellow", $"New {OSSEOUS_ASH} Host");

            using var message = TextBuilder.Get();
            if (!PrependMessage.IsNullOrEmpty())
                message.Append(PrependMessage)
                    .AppendLine().AppendLine();

            message.Append($"Enter the API version used by this host.")
                .AppendLine().Append("Some hosts will report their version number if you go to [host name]/api/status in a web browser.")
                .AppendLine()
                .AppendLine().Append("You can change/update this later if necessary.");

            return await UIUtils.AskNumberAsync(
                Message: message.ToString(),
                Title: title.ToString(),
                Start: DefaultHost.Version,
                Min: 0);
        }

        private static async Task<bool?> ConfirmParsedHost(Host NewHost)
        {
            if (NewHost == null)
            {
                await ShowCancelledAddHost();
                return false;
            }

            using var tB = TextBuilder.Get("The host you've entered was parsed in the following way:")
                .AppendLine()
                .AppendLine().AppendPair(nameof(NewHost.Name), NewHost.Name)
                .AppendLine().AppendPair(nameof(NewHost.Port), (NewHost.Port)?.ToString() ?? "")
                .AppendLine().AppendPair(nameof(NewHost.Encrypted), NewHost.Encrypted)
                .AppendLine().AppendPair(nameof(NewHost.TimeoutMS), NewHost.GetTimeoutString())
                .AppendLine().AppendPair(nameof(NewHost.Version), $"{NewHost.Version}{(NewHost.GetAPIVersionStub() is string apiStub ? $" ({apiStub})" : null)}")
                .AppendLine()
                .AppendLine().Append(NewHost.GetHostNameWithProtocol())
                .AppendLine().AppendPair("Server Status", NewHost.ServerStatusString)
                .AppendLine()
                .AppendLine().Append("Is this correct?");

            switch (await Popup.ShowYesNoCancelAsync(tB.ToString()))
            {
                case DialogResult.Yes:
                    return false;
                case DialogResult.No:
                    return true;
                case DialogResult.Cancel:
                default:
                    await ShowCancelledAddHost();
                    return null;
            }
        }

        private static async Task ShowCancelledAddHost()
            => await Popup.ShowAsync("Addition of new host cancelled.")
            ;

        private static async Task<UIUtils.CascadableResult> AskDoWhatWithHostAsync(HostSetHostPair HostParentPair)
        {
            using var indent = new Indent();

            var host = HostParentPair.Host;
            var hostSet = HostParentPair.HostSet;

            var locationData = hostSet.LocationData;
            var options = new CascadablePickOptionDataSetAsync<HostSetHostPair>(HostParentPair, UIUtils.CascadableResult.Back, UIUtils.CascadableResult.Cancel);
            UIUtils.CascadableResult result;
            using var tB = TextBuilder.Get();
            int defaultSelection = 0;
            try
            {
                do
                {
                    Debug.LogTypeMethod(
                        Indent: indent[1],
                        ArgPairs: new Debug.ArgPair[]
                        {
                            Debug.Arg(nameof(HostParentPair), HostParentPair),
                        });

                    int priority = 1;
                    tB.Clear();
                    options.ClearItems(Dispose: true);

                    tB.Append($"What would you like to do with host ").Append(host.GetHostNameWithProtocol()).Append(", ")
                        .Append("which is in the below location:")
                        .AppendLine()
                        .AppendLine().Append(hostSet.TaggedDisplayName())
                        .AppendLine()
                        .AppendLine().AppendPair("Server Status", host.ServerStatusString);
                    if (host.IsOnCooldown)
                        tB.AppendLine().AppendColored("C", "Host status checks on cooldown.");
                    tB.AppendLine()
                        .AppendLine().AppendPair("Registered as", host.User?.Handle ?? "[not yet registered]");
                    if (host.User != null)
                        tB.AppendLine().AppendPair(nameof(host.User.Status), host.User.Status)
                            .AppendLine().AppendPair(nameof(host.User.Access), host.User.Access);
                    tB.AppendLineEnd();

                    Debug.Log($"if {nameof(host)}.{nameof(host.IsOnCooldown)}", Indent: indent[2]);
                    int priorityHolder = priority++ * 5;
                    if (host.IsOnCooldown)
                    {
                        // Utils.Log($"add clear timeout cooldown");
                        options.Add(new CascadablePickOptionDataAsync<HostSetHostPair>
                        {
                            Text = "clear timeout cooldown",
                            Priority = priorityHolder, // 5
                            Hotkey = 'c',
                            Callback = PerformClearTimeoutAsync,
                        });
                    }
                    Debug.Log($"add modify", Indent: indent[2]);
                    options.Add(new CascadablePickOptionDataAsync<HostSetHostPair>
                    {
                        Text = "modify",
                        Priority = priority++ * 5, // 10
                        Hotkey = 'm',
                        Callback = PerformModifyHostAsync
                    });
                    Debug.Log($"add migrate", Indent: indent[2]);
                    options.Add(new CascadablePickOptionDataAsync<HostSetHostPair>
                    {
                        Text = "migrate",
                        Priority = priority++ * 5, // 15
                        Hotkey = 'M',
                        Callback = PerformMigrateHostAsync
                    });
                    Debug.Log($"add delete", Indent: indent[2]);
                    options.Add(new CascadablePickOptionDataAsync<HostSetHostPair>
                    {
                        Text = "delete",
                        Priority = priority++ * 5, // 20
                        Hotkey = 'd',
                        Callback = PerformDeleteHostAsync,
                    });

                    Debug.Log($"add manage registration", Indent: indent[2]);
                    options.Add(new CascadablePickOptionDataAsync<HostSetHostPair>
                    {
                        Text = $"manage registration: {(host.User != null ? host.User.Handle : "unregistered")?.Colored("rules")}",
                        Priority = priority++ * 5, // 25
                        Hotkey = 'r',
                        Callback = async delegate (HostSetHostPair p)
                        {
                            if (p.Host.IsOnCooldown
                                || !p.Host.IsRunning)
                            {
                                await Popup.ShowAsync($"Connection to {p.Host} is {(p.Host.IsOnCooldown ? "temporarily" : "currently")} unavailable.");
                                return UIUtils.CascadableResult.Continue;
                            }
                            return await PerformManageRegistrationAsync(p);
                        },
                    });

                    Debug.Log($"check toggle session, {nameof(host.HasSession)}: {host.HasSession}", Indent: indent[2]);
                    bool hostCanEndSessionOrIsEnabled = host.HasSession
                        || (!host.IsOnCooldown
                            && host.IsRunning
                            && host.User != null);

                    priorityHolder = priority++ * 5;
                    if (hostCanEndSessionOrIsEnabled)
                    {
                        Debug.Log($"add toggle session, {nameof(host.HasSession)}: {host.HasSession}", Indent: indent[2]);
                        options.Add(new CascadablePickOptionDataAsync<HostSetHostPair>
                        {
                            Text = !host.HasSession ? $"start session" : $"end session",
                            Priority = priorityHolder, // 30
                            Hotkey = 's',
                            Callback = PerformToggleSessionAsync,
                        });
                    }

                    priorityHolder = priority++ * 5;
                    if (!host.PendingUploads.IsNullOrEmpty())
                    {
                        Debug.Log($"add clear pending uploads, {nameof(host.PendingUploads)}: {host.PendingUploads.GetNullString()}", Indent: indent[2]);
                        options.Add(new CascadablePickOptionDataAsync<HostSetHostPair>
                        {
                            Text = $"clear pending uploads",
                            Priority = priorityHolder, // 35
                            Hotkey = 's',
                            Callback = p => Task.Run(async () =>
                            {
                                p.Host?.ClearPending();

                                if ((p.Host?.PendingUploads).IsNullOrEmpty())
                                    await Popup.ShowAsync($"Cleared pending uploads for {p.Host}.");
                                else
                                    await Popup.ShowAsync($"Something went wrong clearing pending uploades for {p.Host}.");

                                return UIUtils.CascadableResult.Continue;
                            }),
                        });
                    }

                    Debug.Log($"call delegate", Indent: indent[2]);
                    ServerUtils.InvokeDoWhatWithHostPickOptionsDelegates(HostParentPair, ref options);

                    Debug.Log($"result {nameof(UIUtils.PerformPickOptionAsync)}", Indent: indent[2]);
                    result = await UIUtils.PerformPickOptionAsync(
                        OptionDataSet: options,
                        Title: $"Manage {OSSEOUS_ASH} Host".Colored("yellow"),
                        Intro: tB.ToString(),
                        IntroIcon: hostSet.GetAshCloudIcon(),
                        DefaultSelected: defaultSelection,
                        LastSelectedCallback: c => defaultSelection = Math.Clamp(c, 0, options.Count - 1));

                    Debug.YehNah($"End of loop?", Good: result.IsContinue() ? null : true, Indent: indent[1]);
                }
                while (result.IsContinue());
            }
            finally
            {
                options.Dispose();
            }

            if (result.IsCancel())
                return result;

            return UIUtils.CascadableResult.Continue;
        }

        private static async Task<UIUtils.CascadableResult> PerformClearTimeoutAsync(HostSetHostPair HostParentPair)
        {
            var host = HostParentPair.Host;
            string hostName = host.GetHostNameWithProtocol();
            string message = $"Are you sure you want clear the timeout cooldown for {hostName}?";
            if ((await Popup.ShowYesNoCancelAsync(message)) == DialogResult.Yes)
                host.ManuallyClearStatusCheckTimer(ReasonForOverride: $"{hostName} was cleared by player via options menu");

            message = $"Timeout cooldown for {hostName} cleared.";
            if (HostParentPair.Host.IsOnCooldown)
                message = $"Failed to clear timeout cooldown for {hostName}.";
            else
            {
                if (await host.GetUserAsync(CatchBadRequest: true) is not User user)
                    await PerformManageRegistrationAsync(HostParentPair);
                else
                    user.CopyTo(ref host.User);
            }

            await Popup.ShowAsync(message);

            return UIUtils.CascadableResult.Continue;
        }

        private static async Task<UIUtils.CascadableResult> PerformModifyNameAsync(Host Host)
        {
            Host.Name = await Popup.AskStringAsync(
                Message: $"Enter a new {nameof(Host.Name)}:",
                Default: Host.Name,
                ReturnNullForEscape: true,
                AllowColorize: false);

            return !Host.Name.IsNullOrEmpty()
                ? UIUtils.CascadableResult.Continue
                : UIUtils.CascadableResult.Back
                ;
        }

        private static async Task<UIUtils.CascadableResult> PerformModifyPortAsync(Host Host)
        {
            Host.Port = await Popup.AskNumberAsync(
                Message: $"Enter a new {nameof(Port)}:",
                Start: Host.Port ?? 0,
                Min: 0);

            return Host.Port == null
                    || Host.Port >= 0
                ? UIUtils.CascadableResult.Continue
                : UIUtils.CascadableResult.Back
                ;
        }

        private static async Task<UIUtils.CascadableResult> PerformToggleEncryptedAsync(Host Host)
            => await FlipEncryptedAsync(Host)
            ? UIUtils.CascadableResult.Continue
            : UIUtils.CascadableResult.Back
            ;

        private static async Task<UIUtils.CascadableResult> PerformModifyTimeoutAsync(Host Host)
        {
            var number = await Popup.AskNumberAsync(
                Message: $"Enter a new Timeout (ms), or -1 for no/unlimited timeout:",
                Start: Host.TimeoutMS,
                Min: -1);

            if (!number.HasValue)
                return UIUtils.CascadableResult.Back;

            Host.TimeoutMS = number.GetValueOrDefault();

            return UIUtils.CascadableResult.Continue;
        }

        private static async Task<UIUtils.CascadableResult> PerformModifyMaxUpAttemptsAsync(Host Host)
        {
            var number = await Popup.AskNumberAsync(
                Message: $"Enter a new Maximum Upload Attempts:",
                Start: Host.MaxUploadAttempts,
                Min: 1);

            if (!number.HasValue)
                return UIUtils.CascadableResult.Back;

            Host.TimeoutMS = number.GetValueOrDefault();

            return UIUtils.CascadableResult.Continue;
        }

        private static async Task<UIUtils.CascadableResult> PerformModifyVersionAsync(Host Host)
        {
            var number = await Popup.AskNumberAsync(
                Message: $"Enter a new API Version:",
                Start: Host.Version,
                Min: 0);

            if (!number.HasValue)
                return UIUtils.CascadableResult.Back;

            Host.Version = number.GetValueOrDefault();

            return UIUtils.CascadableResult.Continue;
        }

        private static async Task<UIUtils.CascadableResult> PerformToggleEnabledAsync(Host Host)
            => await FlipEnabledAsync(Host)
            ? UIUtils.CascadableResult.Continue
            : UIUtils.CascadableResult.Back
            ;

        private static async Task<UIUtils.CascadableResult> PerformModifyHostAsync(HostSetHostPair Pair)
        {
            if (Pair?.IsValid() is not true)
            {
                await Popup.ShowAsync($"Something whent wrong with {Pair?.Host?.GetHostNameWithProtocol() ?? "MISSING_HOST"} in {Pair?.HostSet?.DisplayName() ?? "MISSING_SET"}");
                return UIUtils.CascadableResult.Continue;
            }

            var hostSet = Pair.HostSet;
            var host = Pair.Host;
            using var oldHost = host.Clone();
            host.Unbuild();
            UIUtils.CascadableResult result;
            using var tB = TextBuilder.Get();
            Dictionary<int, Func<Task<UIUtils.CascadableResult>>> buttonCallbacks = null;
            bool wasRunningBefore = host.IsRunning;
            using var options = new CascadablePickOptionDataSetAsync<Host>(host, UIUtils.CascadableResult.Back, UIUtils.CascadableResult.Cancel);
            int defaultSelection = 0;
            do
            {
                int priority = 1;
                tB.Clear();
                options.ClearItems(Dispose: true);

                tB.Append($"Use the options below to modify host ").Append(host.GetHostNameWithProtocol()).Append(", ")
                    .Append("which is in the below location:")
                    .AppendLine()
                    .AppendLine().Append(hostSet.TaggedDisplayName())
                    .AppendLine()
                    .AppendLine().AppendPair("Server Status", host.ServerStatusString)
                    .AppendLineEnd();

                options.Add(new CascadablePickOptionDataAsync<Host>
                {
                    Text = $"Change {nameof(host.Name)}: {host.Name?.Colored("rules")}",
                    Priority = priority++ * 5, // 5
                    Hotkey = 'n',
                    Callback = PerformModifyNameAsync,
                });
                options.Add(new CascadablePickOptionDataAsync<Host>
                {
                    Text = $"Change {nameof(host.Port)}: {(host.Port?.ToString() ?? "none")?.Colored("rules")}",
                    Priority = priority++ * 5, // 10
                    Hotkey = 'p',
                    Callback = PerformModifyPortAsync,
                });
                options.Add(new CascadablePickOptionDataAsync<Host>
                {
                    Text = host.Encrypted.GetCheckboxText(nameof(host.Encrypted)),
                    Priority = priority++ * 5, // 15
                    Hotkey = 'e',
                    Callback = PerformToggleEncryptedAsync,
                });
                options.Add(new CascadablePickOptionDataAsync<Host>
                {
                    Text = $"Change Timeout (ms): {host.GetTimeoutString()?.Colored("rules")}",
                    Priority = priority++ * 5, // 20
                    Hotkey = 't',
                    Callback = PerformModifyTimeoutAsync,
                });
                options.Add(new CascadablePickOptionDataAsync<Host>
                {
                    Text = $"Change Max Upload Attempts: {host.MaxUploadAttempts.ToString().Colored("rules")}",
                    Priority = priority++ * 5, // 25
                    Hotkey = 'm',
                    Callback = PerformModifyMaxUpAttemptsAsync,
                });
                options.Add(new CascadablePickOptionDataAsync<Host>
                {
                    Text = $"Change API {nameof(host.Version)}: {host.Version.ToString().Colored("rules")} ({host.GetAPIVersionStub()})",
                    Priority = priority++ * 5, // 30
                    Hotkey = 'v',
                    Callback = PerformModifyVersionAsync,
                });
                options.Add(new CascadablePickOptionDataAsync<Host>
                {
                    Text = host.GetEnabledCheckbox(),
                    Priority = priority++ * 5, // 35
                    Hotkey = 'E',
                    Callback = PerformToggleEnabledAsync,
                });

                List<QudMenuItem> buttons = null;
                buttonCallbacks?.Clear();
                buttonCallbacks = null;

                if (!host.SameAs(oldHost))
                {
                    options.Add(new CascadablePickOptionDataAsync<Host>
                    {
                        Text = "revert changes"?.Colored("w"),
                        Priority = priority++ * 5, // 45
                        Hotkey = 'u',
                        Icon = new Renderable(
                            Tile: "UI/sw_lastchar.bmp",
                            ColorString: $"&W",
                            TileColor: $"&W",
                            DetailColor: 'w'),
                        Callback = h => Task.Run(delegate ()
                        {
                            oldHost.CopyTo(ref h, SetBuiltTo: true);
                            return UIUtils.CascadableResult.Continue;
                        }),
                    });

                    buttons = UIUtils.SaveButton;
                    buttonCallbacks = new()
                    {
                        { -3, () => PerformSaveHostAsync(host, oldHost, hostSet) }
                    };
                }

                result = await UIUtils.PerformPickOptionAsync(
                    OptionDataSet: options,
                    Title: $"Modify {OSSEOUS_ASH} Host".Colored("yellow"),
                    Intro: tB.ToString(),
                    IntroIcon: hostSet.GetAshCloudIcon(),
                    AdditionalButtons: buttons,
                    DefaultSelected: defaultSelection,
                    LastSelectedCallback: c => defaultSelection = Math.Clamp(c, 0, options.Count - 1),
                    ButtonCallbacks: buttonCallbacks,
                    FinalSelectedCallback: async delegate (PickOptionData<Host, Task<UIUtils.CascadableResult>> o, Task<UIUtils.CascadableResult> r)
                    {
                        var result = (await r?.AwaitResultIfNotIsCompletedSuccessfully());
                        if (result is not UIUtils.CascadableResult.BackSilent)
                        {
                            if (result is not UIUtils.CascadableResult.Continue
                                && !(await AskSureLoseUnsavedAsync(host, oldHost)))
                                r = Task.Run(() => UIUtils.CascadableResult.Continue);
                            else
                            if (result is not UIUtils.CascadableResult.Continue
                                && o?.Element == null)
                                oldHost.CopyTo(ref host, SetBuiltTo: true, ThenDispose: true);
                        }
                        return await UIUtils.ShowEscancellepedAsync(o, r);
                    });
            }
            while (result.ToBool());

            host.Build(Ping: true);

            if (wasRunningBefore != host.IsRunning)
                ServerUtils.ClearLocalReportsCache();

            if (result.IsCancel())
                return result;

            return UIUtils.CascadableResult.Continue;
        }

        private static async Task<UIUtils.CascadableResult> PerformSaveHostAsync(Host Host, Host OldHost, HostSet HostCollection)
        {
            var result = await ConfirmModifiedHostAsync(OldHost, Host);

            if (result.IsCancel())
                return UIUtils.CascadableResult.Cancel;

            if (result.IsContinue())
            {
                HostCollection.Write();
                Host.CopyTo(ref OldHost, SetBuiltTo: true);
                return UIUtils.CascadableResult.BackSilent;
            }
            return UIUtils.CascadableResult.Continue;
        }

        private static async Task<UIUtils.CascadableResult> PerformMigrateHostAsync(HostSetHostPair Pair)
        {
            if (Pair?.IsValid() is not true)
            {
                await Popup.ShowAsync($"Something whent wrong with {Pair?.Host?.GetHostNameWithProtocol() ?? "MISSING_HOST"} in {Pair?.HostSet?.DisplayName() ?? "MISSING_SET"}");
                return UIUtils.CascadableResult.Continue;
            }

            var originHostSet = Pair.HostSet;
            var host = Pair.Host;
            using var options = new CascadablePickOptionDataSetAsync<HostSet>(UIUtils.CascadableResult.Back, UIUtils.CascadableResult.Cancel);
            UIUtils.CascadableResult result;
            do
            {
                using var hostSets = ScopeDisposedList<HostSet>.GetFromPoolFilledWith(ServerUtils.Hosts);
                hostSets.Remove(originHostSet);

                options.ClearItems(Dispose: true);
                options.Add(new CascadablePickOptionDataAsync<HostSet>
                {
                    Element = originHostSet,
                    Text = $"Leave in {originHostSet.TaggedDisplayName()}".Colored("black"),
                    Hotkey = 'x',
                    Callback = hc => Task.Run(() => UIUtils.CascadableResult.BackSilent),
                });

                using var excludedHotkeys = ScopeDisposedList<char>.GetFromPoolFilledWith(options.GetHotkeys());
                foreach (var destinationHostSet in hostSets)
                {
                    options.Add(new CascadablePickOptionDataAsync<HostSet>
                    {
                        Element = destinationHostSet,
                        Text = destinationHostSet.TaggedDisplayName(),
                        Hotkey = options.GetHotkeys().GetNextHotKey(Excluding: excludedHotkeys),
                        Callback = async delegate (HostSet hs)
                        {
                            if (host == null)
                                Utils.Log($"{nameof(host)} is null");
                            if (originHostSet == null)
                                Utils.Log($"{nameof(originHostSet)} is null");
                            if (hs == null)
                                Utils.Log($"{nameof(hs)} is null");

                            if ((await Popup.ShowYesNoCancelAsync(
                                Message: $"Confirm migration of {host.GetHostNameWithProtocol()}\n\n" +
                                    $"From:\n" +
                                    $"{originHostSet.TaggedDisplayName()}\n\n" +
                                    $"To:\n" +
                                    $"{hs.TaggedDisplayName()}"
                                )) == DialogResult.Yes)
                            {
                                hs.WriteRemoveHost(host, Dispose: false);
                                hs.WriteAddHost(host);
                            }
                            return UIUtils.CascadableResult.BackSilent;
                        }
                    });
                }

                result = await UIUtils.PerformPickOptionAsync(
                    OptionDataSet: options,
                    Title: $"Migrate {OSSEOUS_ASH} Host".Colored("yellow"),
                    Intro: $"Which location would you like to migrate host {host.GetHostNameWithProtocol()} to?\n\n",
                    IntroIcon: originHostSet.GetAshCloudIcon());
            }
            while (result.IsContinue());

            if (result.IsCancel())
                return result;

            return UIUtils.CascadableResult.Continue;
        }

        private static async Task<UIUtils.CascadableResult> PerformToggleSessionAsync(HostSetHostPair Pair)
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(Pair), Pair),
                });

            if (Pair?.IsValid() is not true)
            {
                Debug.CheckNah($"{nameof(Pair)} is not {nameof(Pair.IsValid)}", Indent: indent[2]);
                await Popup.ShowAsync($"Something whent wrong with {Pair?.Host?.GetHostNameWithProtocol() ?? "MISSING_HOST"} in {Pair?.HostSet?.DisplayName() ?? "MISSING_SET"}");
                return UIUtils.CascadableResult.Continue;
            }

            var host = Pair.Host;

            Debug.Log($"{nameof(host.HasSession)}: {host.HasSession}", Indent: indent[2]);
            Debug.Log($"{nameof(host.SessionWarningIssued)}: {host.SessionWarningIssued}", Indent: indent[2]);
            if (host.HasSession
                && !host.SessionWarningIssued)
            {
                using var message = TextBuilder.Get($"Are you sure you want to end your session?")
                    .AppendLine()
                    .AppendLine().Append("You will be prompted to start a new session the next time a connection is attempted with this host.")
                    .AppendLine()
                    .AppendLine().Append("If you would like to stop future connections to this host, you may need to disable it first via '")
                        .AppendColored("W", "[m]").Append(" modify'.");

                host.SessionWarningIssued = true;
                switch (await Popup.ShowYesNoCancelAsync(message.ToString()))
                {
                    case DialogResult.No:
                        Debug.CheckNah($"{nameof(Popup.ShowYesNoCancelAsync)}: {DialogResult.No}", Indent: indent[2]);
                        return UIUtils.CascadableResult.Continue;
                    case DialogResult.Cancel:
                        Debug.CheckNah($"{nameof(Popup.ShowYesNoCancelAsync)}: {DialogResult.Cancel}", Indent: indent[2]);
                        return UIUtils.CascadableResult.BackSilent;
                    default:
                        Debug.CheckYeh($"{nameof(Popup.ShowYesNoCancelAsync)}: {DialogResult.Yes}", Indent: indent[2]);
                        break;
                }
            }

            string token = !host.HasSession
                ? await Pair.Host.GetSessionAsync(PushView: true)
                : null
                ;

            host.TryUpdateJwtToken(token);
            return UIUtils.CascadableResult.Continue;
        }

        private static async Task<UIUtils.CascadableResult> PerformManageRegistrationAsync(HostSetHostPair Pair)
        {
            var host = Pair.Host;

            string purpose = "Register";
            string message = "You aren't currently registered with this host.\nBefore registering, if you would like to set a password for use with this host, please enter it below:";

            var user = await host.GetUserAsync(CatchBadRequest: true);
            user?.CopyTo(ref host.User);
            user?.Dispose();

            bool update = false;
            if (host.User != null)
            {
                purpose = "Update";
                message = "Please enter your new password below:";
                update = true;
            }

            if (await host.AskWhatPasswordAsync(
                Purpose: purpose,
                Message: message,
                IncludeNote: true) is string newPassword)
            {
                if (newPassword == null)
                    return UIUtils.CascadableResult.Continue;

                if (await host.CheckRegisterUserAsync(newPassword, update))
                    return UIUtils.CascadableResult.Continue;
            }

            return UIUtils.CascadableResult.Back;
        }

        private static async Task<UIUtils.CascadableResult> PerformDeleteHostAsync(HostSetHostPair Pair)
        {
            if (Pair?.IsValid() is not true)
            {
                await Popup.ShowAsync($"Something whent wrong with {Pair?.Host?.GetHostNameWithProtocol() ?? "MISSING_HOST"} in {Pair?.HostSet?.DisplayName() ?? "MISSING_SET"}");
                return UIUtils.CascadableResult.Continue;
            }

            var hostSet = Pair.HostSet;
            var host = Pair.Host;

            string message = $"Are you sure you want to delete {host.GetHostNameWithProtocol()} from {hostSet.DisplayName()}?";
            if ((await Popup.ShowYesNoCancelAsync(message)) != DialogResult.Yes)
                return UIUtils.CascadableResult.Continue;

            hostSet.WriteRemoveHost(host, Dispose: true);
            return UIUtils.CascadableResult.BackSilent;
        }

        private static async Task<bool> AskSureLoseUnsavedAsync(Host Host, Host OldHost)
            => Host is null // Utils.LogReturn($"Host is null", Host is null)
            || Host.SameAs(OldHost/*, IgnoreDisabled: true*/) // Utils.LogReturn($"Host.SameAs(OldHost)", Host.SameAs(OldHost))
            || (await Popup.ShowYesNoCancelAsync("Your unsaved changes will be lost.\n\nAre you sure?")) == DialogResult.Yes
            //|| Utils.LogReturn($"Are you sure? DialogResult.Yes", (await Popup.ShowYesNoCancelAsync("Your unsaved changes will be lost.\n\nAre you sure?")) == DialogResult.Yes)
            ;

        private static async Task<UIUtils.CascadableResult> ConfirmModifiedHostAsync(Host OldHost, Host ModifiedHost)
        {
            if (ModifiedHost == null
                || OldHost == ModifiedHost)
            {
                await ShowCancelledModifyHost();
                return UIUtils.CascadableResult.Continue;
            }
            using var tB = TextBuilder.Get($"You've made the following changes to host {OldHost.GetHostNameWithProtocol()}:");
            tB.AppendLine();

            bool any = false;
            if (OldHost.Name != ModifiedHost.Name)
            {
                any = true;
                tB.AppendLine().AppendPair(
                    Key: nameof(ModifiedHost.Name),
                    Value: $"\"{OldHost.Name}\" \u001a \"{ModifiedHost.Name}\"");
            }

            if (OldHost.Port != ModifiedHost.Port)
            {
                any = true;
                tB.AppendLine().AppendPair(
                    Key: nameof(ModifiedHost.Port),
                    Value: $"\"{(OldHost.Port)?.ToString() ?? ""}\" \u001a \"{(ModifiedHost.Port)?.ToString() ?? ""}\"");
            }

            if (OldHost.Encrypted != ModifiedHost.Encrypted)
            {
                any = true;
                tB.AppendLine().AppendPair(
                    Key: nameof(ModifiedHost.Encrypted),
                    Value: $"{OldHost.Encrypted.GetCheckbox()} \u001a {ModifiedHost.Encrypted.GetCheckbox()}");
            }

            if (OldHost.TimeoutMS != ModifiedHost.TimeoutMS)
            {
                any = true;
                tB.AppendLine().AppendPair(
                    Key: nameof(ModifiedHost.TimeoutMS),
                    Value: $"\"{OldHost.GetTimeoutString()}\" \u001a \"{ModifiedHost.GetEnabledValueForMenu()}\"");
            }

            if (OldHost.Version != ModifiedHost.Version)
            {
                any = true;
                tB.AppendLine().AppendPair(
                    Key: nameof(ModifiedHost.Version),
                    Value: $"\"{OldHost.Version}\" \u001a \"{ModifiedHost.Version}\"");
            }

            /*if (OldHost.AuthToken != ModifiedHost.AuthToken)
            {
                any = true;
                sB.AppendLine().AppendPair(
                    Key: nameof(ModifiedHost.AuthToken),
                    Value: $"\"{OldHost.AuthToken}\" \u001a \"{ModifiedHost.AuthToken}\"");
            }*/

            if (OldHost.GetEnabledValueForMenu() != ModifiedHost.GetEnabledValueForMenu())
            {
                any = true;
                tB.AppendLine().AppendPair(
                    Key: nameof(ModifiedHost.Enabled),
                    Value: $"{OldHost.GetEnabledCheckbox()} \u001a {ModifiedHost.GetEnabledCheckbox()}");
            }

            if (!any)
                tB.AppendLine().Append("No changes, this is an errored state to be in.");

            tB.AppendLine();
            tB.AppendLine().Append("New host:");
            tB.AppendLine().Append(ModifiedHost.GetHostNameWithProtocol())
                .AppendLine()
                .AppendLine().AppendPair("Server Status", ModifiedHost.ServerStatusString)
                .AppendLine()
                .AppendLine().Append("Is this correct?");

            var confirmResult = await Popup.ShowYesNoCancelAsync(tB.ToString());

            switch (confirmResult)
            {
                case DialogResult.Yes:
                    return UIUtils.CascadableResult.Continue;
                case DialogResult.No:
                    return UIUtils.CascadableResult.BackSilent;
                case DialogResult.Cancel:
                default:
                    await ShowCancelledModifyHost();
                    return UIUtils.CascadableResult.CancelSilent;
            }
        }

        private static async Task ShowCancelledModifyHost()
        {
            await Popup.ShowAsync("Modification of host cancelled.");
        }

        #endregion
        #region BaseBonesSource

        public override bool HasBones(string BonesID)
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(BonesID), $"{{{BonesID}}}"),
                });

            string thisMethod = nameof(HasBones);

            var aResult = ActionResult.GetFailed();
            if (!IsRunning)
            {
                Debug.CheckNah($"not IsRunning", Indent: indent[2]);
                return false;
            }
            if (BonesID.IsNullOrEmpty())
            {
                Debug.CheckNah($"BonesID IsNullOrEmpty", Indent: indent[2]);
                return false;
            }

            string uRI = null;
            HttpWebRequest httpReq = null;
            var route = Routes.CheckBonesID;
            try
            {
                httpReq = CreateWebRequest(route, out uRI, new RouteParam[] { new(nameof(BonesID), BonesID), });
            }
            catch (Exception x)
            {
                route.ErrorFailed("creating", nameof(HttpWebRequest), uRI, x);
                return aResult
                    .SetMessage(route.Failed("creating", nameof(HttpWebRequest), uRI, x.GetType().ToStringWithGenerics()));
            }

            if (httpReq == null)
                return aResult
                    .SetMessage(route.Failed("creating", nameof(HttpWebRequest), uRI, $"{nameof(httpReq)} is null"));

            try
            {
                var httpRes = (HttpWebResponse)httpReq.GetResponse();
                TryUpdateJwtToken(httpRes);
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    Debug.Log(nameof(StreamReader), nameof(streamReader.ReadToEnd), Indent: indent[2]);
                    var result = streamReader.ReadToEnd();
                    if (httpRes.StatusCode == HttpStatusCode.OK
                        || httpRes.StatusCode == HttpStatusCode.NoContent)
                    {
                        Debug.Log(nameof(httpRes.StatusCode), httpRes.StatusCode, Indent: indent[2]);
                        try
                        {
                            Debug.Log(nameof(result), result.GetValueNullOrEmpty(), Indent: indent[2]);
                            return !result.IsNullOrEmpty()
                                && JsonConvert.DeserializeObject<bool>(result);
                        }
                        catch (Exception x)
                        {
                            string warning = $"{thisMethod} received unexpected data from {ToString()} - {httpRes.StatusCode.DisplayString()}";
                            var output = result == ""
                                ? "empty"
                                : result
                                ;

                            Utils.Warn($"{warning} - {nameof(result)}: {output ?? "null"}", x);
                        }

                        return httpRes.StatusCode == HttpStatusCode.OK;
                    }
                    else
                    {
                        Utils.Warn($"{thisMethod} received unexpected status code from {ToString()} - {httpRes.StatusCode.DisplayString()}");
                    }
                }
            }
            catch (WebException x)
            {
                if (HandleTimeoutWebException(x, uRI, GetTimeout()))
                    return false;

                bool updatedToken = TryUpdateJwtToken(x, x.Is403Exception());

                if (x.Is404Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.NotFound.DisplayString()} for {thisMethod} via route {uRI}");
                    return false;
                }
                if (x.Is403Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.Forbidden.DisplayString()} for {thisMethod} via route {uRI}");
                    return false;
                }
                if (x.Is400Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.BadRequest.DisplayString()} for {thisMethod} via route {uRI}");
                    return false;
                }

                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, null, $"{nameof(x.Status)}: {x.Status}");
                // throw new WebException(route.Failed($"receiving", nameof(HttpWebResponse), uRI), x, x.Status, x.Response);
            }
            catch (Exception x)
            {
                route.ErrorFailed("receiving", nameof(HttpWebResponse), uRI, x);
            }

            Debug.CheckNah($"{thisMethod} fell through", Indent: indent[2]);
            return false;
        }

        public override bool HasInfo(string BonesID)
            => HasBones(BonesID)
            ;

        public override bool HasSavGz(string BonesID)
            => HasBones(BonesID)
            ;

        public override bool IsBonesBlocked(string BonesID)
        {
            Utils.WarnOnce($"{GetType().ToStringWithGenerics()} blocking {nameof(SaveBonesInfo)} is not currently supported", new NotImplementedException());
            return false;
        }

        public override async Task<SaveBonesInfo> LoadInfoAsync(string BonesID)
            => SaveBonesJSON.GetInfoFrom(
                BonesJSON: await GetBonesFileFromFromRouteAsync(
                    Route: Routes.BonesInfo,
                    Proc: jT => SaveBonesJSON.Get().FromJToken(jT).MarkAsOnline(this),
                    Parameters: new RouteParam[1]
                    {
                        new(nameof(BonesID), BonesID),
                    }),
                BonesSource: this)
            ;

        public override async Task<IEnumerable<SaveBonesInfo>> LoadInfosAsync(IEnumerable<string> BonesIDs = null)
            => (await GetEnumerableFromRouteAsync<SaveBonesJSON>(
                Route: Routes.BonesInfosByIDs,
                ProcBody: async delegate (StreamWriter sw)
                {
                    if (BonesIDs != null)
                        await sw.WriteJsonObjectAsync(new { BonesIDs = BonesIDs.ToArray() });
                },
                ProcEach: sbj => sbj.MarkAsOnline(this))
                ).Select(sbj => SaveBonesJSON.GetInfoFrom(BonesJSON: sbj, BonesSource: this))
            ;

        public override async Task<BonesSpec> LoadSpecAsync(string BonesID)
            => await GetBonesFileFromFromRouteAsync(
                Route: Routes.BonesSpec,
                Proc: jT => BonesSpec.Get().FromJToken(jT),
                Parameters: new RouteParam[1]
                {
                    new(nameof(BonesID), BonesID),
                })
            ;

        public override async Task<BonesStats> LoadStatsAsync(string BonesID)
            => await GetBonesFileFromFromRouteAsync(
                Route: Routes.BonesStatSetUser,
                Proc: jT => BonesStats.Get().FromJToken(jT),
                Parameters: new RouteParam[2]
                {
                    new(nameof(BonesID), BonesID),
                    new(nameof(UserID), UserID),
                })
            ;

        public override async Task<ModRecordSet> LoadModConfigAsync(string BonesID)
            => await GetBonesFileFromFromRouteAsync(
                Route: Routes.BonesModConfig,
                Proc: jT => ModRecordSet.Get().FromJToken(jT),
                Parameters: new RouteParam[1]
                {
                    new(nameof(BonesID), BonesID),
                })
            ;

        public async Task<byte[]> GetBonesSavGzAsync(string BonesID, bool Retry = true)
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(BonesID), $"{{{BonesID}}}"),
                    Debug.Arg(nameof(Retry), Retry),
                });

            if (!IsRunning)
            {
                Debug.CheckNah($"{nameof(Host)} not running", Indent: indent[2]);
                return null;
            }

            if (BonesID.IsNullOrEmpty())
            {
                Debug.CheckNah($"{nameof(BonesID)} is null", Indent: indent[2]);
                return null;
            }

            if (!await CheckRegisterUserAsync())
            {
                Debug.CheckNah($"Failed {nameof(CheckRegisterUserAsync)}", Indent: indent[2]);
                return null;
            }

            string uRI = null;
            HttpWebRequest httpReq = null;
            var route = Routes.LoadBones;
            try
            {
                httpReq = CreateWebRequest(route, out uRI, new RouteParam[] { new(nameof(BonesID), BonesID) });
            }
            catch (Exception x)
            {
                route.ErrorFailed("creating", nameof(HttpWebRequest), uRI, x);
                return null;
            }

            if (httpReq == null)
            {
                Debug.CheckNah($"{nameof(httpReq)} is null", Indent: indent[2]);
                return null;
            }

            try
            {
                var httpRes = (HttpWebResponse)await httpReq.GetResponseAsync();
                TryUpdateJwtToken(httpRes);
                Debug.Log(nameof(httpRes.GetResponseStream), Indent: indent[2]);
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    try
                    {
                        Debug.Log(nameof(Extensions.ReadAllBytesAsync), Indent: indent[2]);
                        if ((await streamReader.ReadAllBytesAsync()) is byte[] rawBuffer)
                        {
                            string sizeString = Buffer.ByteLength(rawBuffer).FormatBytes();
                            string message = $"{nameof(GetBonesSavGzAsync)} got a {typeof(byte[]).ToStringWithGenerics()} from {ToString()} ({sizeString}) - {httpRes.StatusCode.DisplayString()}";
                            Debug.CheckYeh(message, Indent: indent[2]);
                            return rawBuffer;
                        }
                    }
                    catch (Exception x)
                    {
                        Utils.Error($"{nameof(GetBonesSavGzAsync)} failed to get a Bones SavGz from {ToString()}" +
                            $" - {httpRes.StatusCode.DisplayString()}", x);
                        return null;
                    }
                }
                Utils.Warn($"{nameof(GetBonesSavGzAsync)} failed to get a Bones SavGz from {ToString()}" +
                    $" - {httpRes.StatusCode.DisplayString()}");
            }
            catch (WebException x)
            {
                if (!HandleTimeoutWebException(x, uRI, GetTimeout()))
                    throw new WebException(route.Failed($"receiving", nameof(HttpWebResponse), uRI), x, x.Status, x.Response);

                TryUpdateJwtToken(x);

                if (x.Is403Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.Forbidden.DisplayString()} for {nameof(GetBonesSavGzAsync)} via route {uRI}");
                    return Retry
                        ? await Handle403Exception(x, async () => await GetBonesSavGzAsync(BonesID, Retry: false))
                        : default
                        ;
                }

                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, null, $"{nameof(x.Status)}: {x.Status}");
            }
            catch (Exception x)
            {
                route.ErrorFailed("receiving", nameof(HttpWebResponse), uRI, x);
            }
            Debug.CheckNah($"Fell through!", Indent: indent[2]);
            return null;
        }

        public override async Task<BonesSavGz> LoadSavGzAsync(string BonesID)
        {
            if (await GetBonesSavGzAsync(BonesID) is byte[] savGz)
                return BonesSavGz.Get(BonesID, savGz);

            return null;
        }

        public async Task<ActionResult> IncrementStatAsync(
            string BonesID,
            string StatName,
            bool Retry
            )
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(BonesID), $"{{{BonesID}}}"),
                    Debug.Arg(nameof(StatName), StatName),
                    Debug.Arg(nameof(Retry), Retry),
                });

            string thisMethod = nameof(IncrementStatAsync);

            var aResult = ActionResult.GetFailed();
            if (!IsRunning)
                return aResult
                    .SetMessage($"{nameof(Host)} not running");

            if (BonesID.IsNullOrEmpty())
                return aResult
                    .SetMessage($"{nameof(BonesID)} is null");

            if (!await CheckRegisterUserAsync())
                return aResult
                    .SetMessage($"{nameof(CheckRegisterUserAsync)} failed");

            string uRI = null;
            HttpWebRequest httpReq = null;
            var route = Routes.UpdateBonesStats;
            try
            {
                httpReq = CreateWebRequest(route, out uRI, new RouteParam[] { new(nameof(BonesID), BonesID), new(nameof(StatName), StatName), });
            }
            catch (Exception x)
            {
                route.ErrorFailed("creating", nameof(HttpWebRequest), uRI, x);
                return aResult
                    .SetMessage(route.Failed("creating", nameof(HttpWebRequest), uRI, x.GetType().ToStringWithGenerics()));
            }

            if (httpReq == null)
                return aResult
                    .SetMessage(route.Failed("creating", nameof(HttpWebRequest), uRI, $"{nameof(httpReq)} is null"));

            try
            {
                var httpRes = (HttpWebResponse)httpReq.GetResponse();
                TryUpdateJwtToken(httpRes);
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    Debug.Log(nameof(StreamReader), nameof(streamReader.ReadToEndAsync), Indent: indent[2]);
                    var result = await streamReader.ReadToEndAsync();
                    if (httpRes.StatusCode == HttpStatusCode.OK)
                    {
                        Debug.Log(nameof(httpRes.StatusCode), httpRes.StatusCode, Indent: indent[2]);
                        if (JObject.Parse(result) is JObject jObject)
                        {
                            try
                            {
                                if (jObject["BonesStats"].ToString() is not string bonesStats)
                                {
                                    string warning = $"{thisMethod} failed to deserialize {nameof(jObject)}[\"BonesStats\"] to {typeof(string)}";
                                    Utils.Warn(warning);
                                    aResult
                                        .SetCompletedWithWarnings()
                                        .AppendMessage(warning);
                                }
                                else
                                    aResult
                                        .SetSuccess()
                                        .AppendMessage(bonesStats);
                            }
                            catch (Exception x)
                            {
                                Utils.Error($"{thisMethod} failed to deserialize {nameof(jObject)}[\"token\"] to {typeof(User)}", x);
                            }

                            Debug.Log(nameof(jObject), jObject.GetNullString(), Indent: indent[2]);
                            try
                            {
                                if (jObject["info"]?.ToString() is string info)
                                {
                                    string warning = $"{thisMethod} received warning from server: {info}";
                                    Utils.Warn(warning);
                                    aResult
                                        .SetCompletedWithWarnings()
                                        .AppendMessage(info);
                                }
                            }
                            catch (Exception x)
                            {
                                Utils.Error($"{thisMethod} failed to deserialize {nameof(jObject)}[\"info\"] to {typeof(string)}", x);
                            }

                            return aResult;
                        }
                        else
                        {
                            string warning = $"{thisMethod} received unexpected data from {ToString()} - {httpRes.StatusCode.DisplayString()}";
                            var output = result == ""
                                ? "empty"
                                : result
                                ;

                            Utils.Warn($"{warning} - {nameof(result)}: {output ?? "null"}");
                            aResult.AppendMessage(warning);
                        }
                    }
                    else
                    {
                        string warning = $"{thisMethod} received unexpected status code from {ToString()} - {httpRes.StatusCode.DisplayString()}";
                        Utils.Warn(warning);
                        aResult.AppendMessage(warning);
                    }
                }
            }
            catch (WebException x)
            {
                if (HandleTimeoutWebException(x, uRI, GetTimeout()))
                    return aResult
                        .SetPending()
                        .SetMessage($"Timeout exception handled")
                        .AppendCaught(x);

                bool updatedToken = TryUpdateJwtToken(x, x.Is403Exception());

                if (x.Is404Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.NotFound.DisplayString()} for {thisMethod} via route {uRI}");
                    return aResult
                        .SetMessage(HttpStatusCode.BadRequest.DisplayString())
                        .AppendCaught(x);
                }
                if (x.Is403Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.Forbidden.DisplayString()} for {thisMethod} via route {uRI}");
                    return Retry
                        ? await Handle403Exception(
                            x: x,
                            Proc: async () => await IncrementStatAsync(BonesID, StatName, Retry: false),
                            InvalidJwtUnless: () => updatedToken)
                        : aResult
                            .SetFailed()
                            .SetMessage($"{HttpStatusCode.Forbidden.DisplayString()} after {nameof(Retry)}")
                            .AppendCaught(x)
                        ;
                }
                if (x.Is400Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.BadRequest.DisplayString()} for {thisMethod} via route {uRI}");
                    return aResult
                        .SetMessage(HttpStatusCode.BadRequest.DisplayString())
                        .AppendCaught(x);
                }

                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, null, $"{nameof(x.Status)}: {x.Status}");
                aResult
                    .SetMessage(route.Failed($"receiving", nameof(HttpWebResponse), uRI))
                    .AppendCaught(x);
                // throw new WebException(route.Failed($"receiving", nameof(HttpWebResponse), uRI), x, x.Status, x.Response);
            }
            catch (Exception x)
            {
                route.ErrorFailed("receiving", nameof(HttpWebResponse), uRI, x);
                aResult
                    .SetMessage(route.Failed("receiving", nameof(HttpWebResponse), uRI, x.GetType().ToStringWithGenerics()))
                    .AppendCaught(x);
            }

            Debug.CheckNah($"{thisMethod} fell through", Indent: indent[2]);
            return aResult.AppendMessage($"Fell through.");
        }

        public override async Task<ActionResult> IncrementStatAsync(string BonesID, string StatName)
            => await IncrementStatAsync(BonesID, StatName, Retry: true)
            ;

        public HttpWebRequest CreatePostBonesInfoRequest(
            PendingUpload PendingUpload,
            out string URI,
            bool Silent = false
            )
        {
            URI = null;
            HttpWebRequest httpReq = null;
            var route = Routes.NewBonesInfo;
            try
            {
                httpReq = CreateWebRequest(
                    Route: route,
                    Proc: async sw => await sw.WriteJsonObjectAsync(PendingUpload.BonesRecord),
                    URI: out URI);
            }
            catch (Exception x)
            {
                route.ErrorFailed($"creating", nameof(HttpWebRequest), URI, x);
                return null;
            }

            if (httpReq == null)
            {
                if (!Silent)
                    route.WarnFailed($"creating", nameof(HttpWebRequest), URI);
            }
            return httpReq;
        }

        public async Task<HttpWebResponse> GetPostBonesInfoResponseAsync(
            HttpWebRequest HttpReq,
            string URI,
            Action<HttpStatusCode> StatusCodeCallback = null,
            bool Retry = true
            )
        {
            HttpWebResponse httpRes = null;
            string warnMessage = null;
            try
            {
                httpRes = (HttpWebResponse)await HttpReq.GetResponseAsync();
                StatusCodeCallback?.Invoke(httpRes.StatusCode);
                TryUpdateJwtToken(httpRes);
            }
            catch (WebException x)
            {
                warnMessage = $"; Caught {x.GetType().ToStringWithGenerics()} with {nameof(WebExceptionStatus)} {x.Status} during resposne from {ToString()}";
                TryUpdateJwtToken(JWT_INVALID);
                if (HandleTimeoutWebException(x, URI, GetTimeout()))
                    return null;

                if (x.Is403Exception())
                {
                    Routes.NewBonesInfo.ErrorFailed($"receiving", nameof(HttpWebResponse), URI, x, warnMessage);
                    TryUpdateJwtToken(JWT_INVALID);
                    return null;
                }
                throw new WebException(Routes.NewBonesInfo.Failed($"receiving", nameof(HttpWebResponse), URI, warnMessage), x, x.Status, x.Response);
            }
            catch (Exception x)
            {
                warnMessage ??= $"; Caught {x.GetType().ToStringWithGenerics()} during resposne from {ToString()}";
                Routes.NewBonesInfo.ErrorFailed($"receiving", nameof(HttpWebResponse), URI, x, warnMessage);
                TryUpdateJwtToken(JWT_INVALID);
            }
            return httpRes;
        }

        public HttpWebRequest CreatePutBonesSavGzRequest(
            PendingUpload PendingUpload,
            out string URI,
            bool Silent = false
            )
        {
            URI = null;
            HttpWebRequest httpReq = null;
            var route = Routes.NewBonesSavGz;
            try
            {
                httpReq = CreateWebRequest(
                    Route: route,
                    Proc: async delegate (StreamWriter streamWriter)
                    {
                        using (var savGzStream = new System.IO.MemoryStream(PendingUpload.SavGz))
                        {
                            await savGzStream.CopyToAsync(streamWriter.BaseStream);
                        }
                    },
                    URI: out URI,
                    RouteParams: new RouteParam[]
                    {
                        new(nameof(PendingUpload.BonesID), PendingUpload.BonesID)
                    });

                PendingUpload.AppendAuthHeader(httpReq);
            }
            catch (Exception x)
            {
                route.ErrorFailed($"creating", nameof(HttpWebRequest), URI, x);
                return null;
            }

            if (httpReq == null)
            {
                if (!Silent)
                    route.WarnFailed($"creating", nameof(HttpWebRequest), URI);
            }
            return httpReq;
        }

        public async Task<HttpWebResponse> GetPutBonesSavGzResponseAsync(
            HttpWebRequest HttpReq,
            string URI,
            bool Rethrow = false,
            bool Retry = true
            )
        {
            HttpWebResponse httpRes = null;
            string warnMessage = null;
            try
            {
                httpRes = (HttpWebResponse)await HttpReq.GetResponseAsync();
                TryUpdateJwtToken(httpRes);
            }
            catch (WebException x)
            {
                if (!HandleTimeoutWebException(x, URI, GetTimeout()))
                {
                    warnMessage = $"; Caught {x.GetType().Name} with {nameof(WebExceptionStatus)} {x.Status} during response from {ToString()}";
                    throw new WebException(Routes.NewBonesSavGz.Failed($"receiving", nameof(HttpWebResponse), URI), x, x.Status, x.Response);
                }
                if (x.Is403Exception())
                {
                    TryUpdateJwtToken(JWT_INVALID);
                    warnMessage = $"; Caught {x.GetType().Name} with {nameof(WebExceptionStatus)} {x.Status} during resposne from {ToString()}";
                    throw new WebException(Routes.NewBonesSavGz.Failed($"receiving", nameof(HttpWebResponse), URI), x, x.Status, x.Response);
                }
            }
            catch (Exception x)
            {
                warnMessage ??= $"; Caught {x.GetType().ToStringWithGenerics()} during response from {ToString()}";
                Routes.NewBonesSavGz.ErrorFailed($"receiving", nameof(HttpWebResponse), URI, x, warnMessage);
                if (Rethrow)
                    throw new Exception(Routes.NewBonesSavGz.Failed($"receiving", nameof(HttpWebResponse), URI), x);
            }
            return httpRes;
        }

        public override async Task<ActionResult> SaveInfoAsync(BonesRecord BonesRecord)
            => await SaveBonesAsync(BonesRecord, LoadSavGz(BonesRecord.BonesID))
            ;

        public override async Task<ActionResult> SaveSavGzAsync(BonesSavGz BonesSavGz)
        {
            using (var record = BonesRecord.Get(LoadInfo(BonesSavGz.ID)))
            {
                return await SaveBonesAsync(record, BonesSavGz);
            }
        }

        public virtual async Task<bool> SaveBonesAsync(
            BonesRecord BonesRecord,
            BonesSavGz BonesSavGz,
            Action<ResponseInfo> ResponseCallback
            )
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(BonesRecord), BonesRecord != null),
                    Debug.Arg(nameof(BonesSavGz), BonesSavGz != null),
                    Debug.Arg($"out {nameof(BonesSavGz)}"),
                });

            var responseInfo = ResponseInfo.Get(
                Host: this,
                Success: false,
                Message: "Unknown Response");

            if (!IsRunning)
            {
                Debug.Log($"{nameof(Host)} not running", Indent: indent[2]);
                responseInfo.StatusCode = HttpStatusCode.ServiceUnavailable;
                responseInfo.Message = "Host is not running";
                ResponseCallback?.Invoke(responseInfo);
                return false;
            }

            // await ServerUtils.WebContext;
            string bonesID = BonesRecord.BonesID;
            PendingUpload pendingUpload = null;
            lock (_PendingUploadsLock)
            {
                if (PendingUploads.TryGetValue(bonesID, out pendingUpload))
                {
                    if (pendingUpload.BonesRecord.SaveBonesJSON.SaveTimeValue >= BonesRecord.SaveBonesJSON.SaveTimeValue)
                    {
                        Debug.CheckYeh($"{nameof(PendingUploads)} contains newer {{{bonesID}}}, returning true without new {nameof(PendingUpload)}", Indent: indent[2]);
                        responseInfo.StatusCode = HttpStatusCode.NotModified;
                        responseInfo.Message = "Host already has newer bones with this ID";
                        ResponseCallback?.Invoke(responseInfo);
                        return true;
                    }

                    Debug.YehNah($"{nameof(PendingUploads)} contains older {{{bonesID}}}, disposing old", Indent: indent[2]);
                    pendingUpload.ForceDispose = true;
                    pendingUpload.Dispose();
                }

                PendingUploads[bonesID] = PendingUpload.Get(this, bonesID, BonesRecord, BonesSavGz);

                Debug.YehNah($"{nameof(PendingUploads)} assigned new {nameof(PendingUpload)} for {{{bonesID}}}", Indent: indent[2]);
                pendingUpload = PendingUploads[bonesID];
            }

            if (pendingUpload == null)
            {
                responseInfo.Message = $"Host failed to produce new {nameof(PendingUpload)}";
                ResponseCallback?.Invoke(responseInfo);
                return false;
            }

            //responseInfo = PendingUploads[bonesID].Attempt(Silent: true);
            var result = await pendingUpload.TryUploadAsync(Silent: true, ResponseCallback: ri => responseInfo = ri);
            ResponseCallback?.Invoke(responseInfo);
            Debug.YehNah($"Response after TryUploadAsync: {responseInfo.Message ?? "NO_RESPONSE"}", Good: responseInfo.Success, Indent: indent[2]);
            return true;
        }

        public override async Task<ActionResult> SaveBonesAsync(BonesRecord BonesRecord, BonesSavGz BonesSavGz)
        {
            ResponseInfo responseInfo = default;
            var saved = await SaveBonesAsync(BonesRecord, BonesSavGz, ri => responseInfo = ri);
            var result = ActionResult.GetFailed();
            lock (_PendingUploadsLock)
            {
                if (PendingUploads.TryGetValue(BonesRecord.BonesID, out var pendingUpload))
                {
                    if (!pendingUpload.ForceDispose
                        && !pendingUpload.Success)
                        return result.SetPending()
                            .SetMessage($"Bones upload pending, {responseInfo.Message}");

                    saved = false;
                }
            }
            if (saved)
                return result.SetSuccess()
                    .SetMessage("Bones uploaded");

            return result
                .SetMessage($"Bones upload failed - {responseInfo.StatusCode.DisplayString()} - {responseInfo.Message}");
            
            /*
            // var originalContext = The.CurrentContext;
            await ServerUtils.WebContext;
            lock (ServerUtils.WebActions)
            {
                ServerUtils.WebActions.Enqueue(new PendingWebAction<ActionResult>
                {
                    CompletionSource = new TaskCompletionSource<ActionResult>(),
                    Task = Task.Run(async () =>
                    {
                        ResponseInfo responseInfo = default;
                        var saved = await SaveBonesAsync(BonesJSON, BonesSavGz, ri => responseInfo = ri);
                        var result = ActionResult.NewFailed();
                        if (PendingUploads.TryGetValue(BonesJSON.ID, out var pendingUpload))
                        {
                            if (!pendingUpload.ForceDispose
                                && !pendingUpload.Success)
                                return result.SetPending()
                                    .SetMessage($"Bones upload pending, {responseInfo.Message}");

                            saved = false;
                        }

                        if (saved)
                            return result.SetSuccess()
                                .SetMessage("Bones uploaded");

                        return result
                            .SetMessage($"Bones upload failed - {responseInfo.StatusCode.DisplayString()} - {responseInfo.Message}");
                    })
                });
            }
            return ActionResult.NewPending($"Bones added to upload queue for {DisplayName}");*/
        }

        public override async Task<ActionResult> BlockBonesAsync(string BonesID)
        {
            Utils.WarnOnce($"{GetType().ToStringWithGenerics()}.{nameof(BlockBones)} is not currently supported", new NotImplementedException());
            return await Task.Run(() => ActionResult.GetFailed().SetMessage("Unsupported"));
        }

        public override async Task<ActionResult> UnblockBonesAsync(string BonesID)
        {
            Utils.WarnOnce($"{GetType().ToStringWithGenerics()}.{nameof(UnblockBones)} is not currently supported", new NotImplementedException());
            return await Task.Run(() => ActionResult.GetFailed().SetMessage("Unsupported"));
        }

        public async Task<ActionResult> DeleteBonesAsync(string BonesID, bool Retry)
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(BonesID), $"{{{BonesID}}}"),
                    Debug.Arg(nameof(Retry), Retry),
                });

            string thisMethod = nameof(DeleteBonesAsync);

            var aResult = ActionResult.GetFailed();
            if (!IsRunning)
                return aResult
                    .SetMessage($"{nameof(Host)} not running");

            if (BonesID.IsNullOrEmpty())
                return aResult
                    .SetMessage($"{nameof(BonesID)} is null");

            if (!await CheckRegisterUserAsync())
                return aResult
                    .SetMessage($"{nameof(CheckRegisterUserAsync)} failed");

            string uRI = null;
            HttpWebRequest httpReq = null;
            var route = Routes.DeleteBones;
            try
            {
                httpReq = CreateWebRequest(route, out uRI, new RouteParam[] { new(nameof(BonesID), BonesID) });
            }
            catch (Exception x)
            {
                route.ErrorFailed("creating", nameof(HttpWebRequest), uRI, x);
                return aResult
                    .SetMessage(route.Failed("creating", nameof(HttpWebRequest), uRI, x.GetType().ToStringWithGenerics()));
            }

            if (httpReq == null)
                return aResult
                    .SetMessage(route.Failed("creating", nameof(HttpWebRequest), uRI, $"{nameof(httpReq)} is null"));

            try
            {
                var httpRes = (HttpWebResponse)httpReq.GetResponse();
                TryUpdateJwtToken(httpRes);
                using (var streamReader = new StreamReader(httpRes.GetResponseStream()))
                {
                    Debug.Log(nameof(StreamReader), nameof(streamReader.ReadToEndAsync), Indent: indent[2]);
                    var result = await streamReader.ReadToEndAsync();
                    if (httpRes.StatusCode == HttpStatusCode.OK
                        || httpRes.StatusCode == HttpStatusCode.NoContent)
                    {
                        Debug.Log(nameof(httpRes.StatusCode), httpRes.StatusCode, Indent: indent[2]);
                        if (!result.IsNullOrEmpty())
                        {
                            Debug.Log(nameof(result), result, Indent: indent[2]);
                            return aResult
                                .SetSuccess()
                                .SetMessage(result);
                        }
                        else
                        {
                            string warning = $"{thisMethod} received unexpected data from {ToString()} - {httpRes.StatusCode.DisplayString()}";
                            var output = result == ""
                                ? "empty"
                                : result
                                ;

                            Utils.Warn($"{warning} - {nameof(result)}: {output ?? "null"}");
                            aResult.AppendMessage(warning);
                        }
                    }
                    else
                    {
                        string warning = $"{thisMethod} received unexpected status code from {ToString()} - {httpRes.StatusCode.DisplayString()}";
                        Utils.Warn(warning);
                        aResult.AppendMessage(warning);
                    }
                }
            }
            catch (WebException x)
            {
                if (HandleTimeoutWebException(x, uRI, GetTimeout()))
                    return aResult
                        .SetPending()
                        .SetMessage($"Timeout exception handled")
                        .AppendCaught(x);

                bool updatedToken = TryUpdateJwtToken(x, x.Is403Exception());

                if (x.Is404Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.NotFound.DisplayString()} for {thisMethod} via route {uRI}");
                    return aResult
                        .SetMessage(HttpStatusCode.BadRequest.DisplayString())
                        .AppendCaught(x);
                }
                if (x.Is403Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.Forbidden.DisplayString()} for {thisMethod} via route {uRI}");
                    return Retry
                        ? await Handle403Exception(
                            x: x,
                            Proc: async () => await DeleteBonesAsync(BonesID, Retry: false),
                            InvalidJwtUnless: () => updatedToken)
                        : aResult
                            .SetFailed()
                            .SetMessage($"{HttpStatusCode.Forbidden.DisplayString()} after {nameof(Retry)}")
                            .AppendCaught(x)
                        ;
                }
                if (x.Is400Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.BadRequest.DisplayString()} for {thisMethod} via route {uRI}");
                    return aResult
                        .SetMessage(HttpStatusCode.BadRequest.DisplayString())
                        .AppendCaught(x);
                }

                route.ErrorFailed($"receiving", nameof(HttpWebResponse), uRI, null, $"{nameof(x.Status)}: {x.Status}");
                aResult
                    .SetMessage(route.Failed($"receiving", nameof(HttpWebResponse), uRI))
                    .AppendCaught(x);
                // throw new WebException(route.Failed($"receiving", nameof(HttpWebResponse), uRI), x, x.Status, x.Response);
            }
            catch (Exception x)
            {
                route.ErrorFailed("receiving", nameof(HttpWebResponse), uRI, x);
                aResult
                    .SetMessage(route.Failed("receiving", nameof(HttpWebResponse), uRI, x.GetType().ToStringWithGenerics()))
                    .AppendCaught(x);
            }

            if (!HasBones(BonesID))
            {
                Debug.YehNah($"{thisMethod} succeeded despite errros", Indent: indent[2]);
                return aResult
                    .SetCompletedWithWarnings()
                    .AppendMessage($"Bones no longer present on server")
                    ;
            }
            Debug.CheckNah($"{thisMethod} fell through", Indent: indent[2]);
            return aResult.AppendMessage($"Fell through.");
        }

        public override async Task<ActionResult> DeleteBonesAsync(string BonesID)
            => await DeleteBonesAsync(BonesID, Retry: true)
            ;

        private async Task<ActionResult> HandleBonesDeletionAsync(
            string BonesID,
            [CallerMemberName] string CallingMethod = ""
            )
        {
            var result = ActionResult.GetFailed($"{SourceID} cannot {CallingMethod}");
            if (BonesID.IsNullOrEmpty())
                return result.AppendMessage($"BonesID null");

            if (!HasBones(BonesID))
                return result.AppendMessage($"No Bones with ID {{{BonesID}}}");

            return await DeleteBonesAsync(BonesID);
        }

        public override async Task<ActionResult> DeleteInfoAsync(string BonesID)
            => await HandleBonesDeletionAsync(BonesID)
            ;

        public override async Task<ActionResult> DeleteSavGzAsync(string BonesID)
            => await HandleBonesDeletionAsync(BonesID)
            ;

        [RegisterMethodForDebug(false)]
        [RegisterMethodForDebug(false, typeof(SaveBonesJSON))]
        [RegisterMethodForDebug(false, typeof(BonesSpec))]
        [RegisterMethodForDebug(false, typeof(BonesStats))]
        [RegisterMethodForDebug(false, typeof(ModRecordSet))]
        private T GetBonesFileFromWebRequest<T>(
            Route Route,
            HttpWebRequest HttpReq,
            string URI,
            Func<JToken, T> Proc,
            [CallerMemberName] string CallingMethod = ""
            )
            where T : class, IBonesFile, new()
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(Route), Route.Value),
                    Debug.Arg(nameof(HttpReq), HttpReq.GetNullString()),
                    Debug.Arg(nameof(URI), URI),
                    Debug.Arg(nameof(Proc), Proc.GetNullString()),
                    Debug.Arg(nameof(CallingMethod), CallingMethod),
                });

            try
            {
                HttpStatusCode statusCode = default;
                string result = null;
                if (!TryGetResultAndStatus(
                    HttpReq: HttpReq,
                    Route: Route,
                    URI: URI,
                    StatusCodeCallback: sc => statusCode = sc,
                    ResultCallback: r => result = r))
                    return null;

                // bool noContent = false;
                Debug.Log(nameof(statusCode), Indent: indent[2]);
                if (statusCode == HttpStatusCode.OK)
                {
                    Debug.Log(nameof(JObject), Indent: indent[2]);
                    try
                    {
                        if (JObject.Parse(result) is JObject jObject)
                        {
                            try
                            {
                                Debug.Log(nameof(jObject.ToObject), Indent: indent[2]);
                                if (Proc.Invoke(jObject) is T output)
                                {
                                    Debug.Log($"Have a {nameof(result)}", Indent: indent[2]);
                                    Debug.CheckYeh(nameof(output), Indent: indent[1]);
                                    return output;
                                }
                                else
                                {
                                    Utils.Warn($"{CallingMethod} received unexpected data from {ToString()}" +
                                        $" - {statusCode.DisplayString()} - {jObject}");
                                }

                            }
                            catch (Exception x)
                            {
                                Utils.Error($"{CallingMethod} failed to deserialize {nameof(jObject)} to {typeof(T[])}", x);
                            }
                        }
                        else
                        {
                            Utils.Warn($"{CallingMethod} received unexpected data from {ToString()}" +
                                $" - {statusCode.DisplayString()} - {result}");
                        }
                    }
                    catch (Exception x)
                    {
                        Utils.Error($"{CallingMethod} received unexpected data from {ToString()}" +
                            $" - {statusCode.DisplayString()} - {result}", x);
                    }
                }
                else
                if (statusCode == HttpStatusCode.NoContent)
                {
                    Debug.CheckYeh(statusCode.ToString(), Indent: indent[1]);
                    // Utils.Log($"{4.Indent()}No Content");
                    // noContent = true;
                }
                else
                {
                    Debug.CheckYeh(statusCode.ToString(), Indent: indent[1]);
                    Utils.Warn($"{CallingMethod} received unexpected status code from {ToString()}" +
                        $" - {statusCode.DisplayString()}");
                }
                /*if (!noContent)
                    Utils.Log($"{4.Indent()}Failed");*/
            }
            catch (WebException x)
            {
                if (!HandleTimeoutWebException(x, URI, GetTimeout()))
                    throw new WebException(Route.Failed($"receiving", nameof(HttpWebResponse), URI), x, x.Status, x.Response);
            }
            catch (Exception x)
            {
                Route.ErrorFailed($"receiving", nameof(HttpWebResponse), URI, x);
            }
            Debug.CheckNah($"Fell through catch!", Indent: indent[1]);
            return null;
        }

        [RegisterAsyncMethodForDebug(false)]
        [RegisterAsyncMethodForDebug(false, typeof(SaveBonesJSON))]
        [RegisterAsyncMethodForDebug(false, typeof(BonesSpec))]
        [RegisterAsyncMethodForDebug(false, typeof(BonesStats))]
        [RegisterAsyncMethodForDebug(false, typeof(ModRecordSet))]
        private async Task<T> GetBonesFileFromFromRouteAsync<T>(
            Route Route,
            Func<JToken, T> Proc,
            RouteParam[] Parameters = null,
            bool Retry = true,
            [CallerMemberName] string CallingMethod = ""
            )
            where T : class, IBonesFile, new()
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(Route), Route.Value),
                    Debug.Arg(nameof(Proc), Proc.GetNullString()),
                    Debug.Arg(nameof(Parameters), Parameters?.Length ?? -1),
                    Debug.Arg(nameof(CallingMethod), CallingMethod),
                });

            string thisMethod = nameof(GetBonesFileFromFromRouteAsync);
            string callingThisMethod = $"{CallingMethod} -> {thisMethod}";
            if (!IsRunning)
            {
                Debug.CheckNah($"{nameof(Host)} is not running, unable to {callingThisMethod}", Indent: indent[2]);
                return null;
            }

            if (!await CheckRegisterUserAsync())
            {
                Debug.CheckNah($"{nameof(Host)} has no registered user, unable to {callingThisMethod}", Indent: indent[2]);
                return null;
            }

            string uRI = null;
            HttpWebRequest httpReq = null;
            try
            {
                Debug.Log($"{callingThisMethod} >>> {nameof(CreateWebRequest)}", Indent: indent[2]);
                httpReq = CreateWebRequest(
                    Route: Route,
                    URI: out uRI,
                    RouteParams: Parameters);
            }
            catch (Exception x)
            {
                Route.ErrorFailed("creating", nameof(HttpWebRequest), uRI, x);
                return null;
            }

            if (httpReq == null)
            {
                Debug.CheckNah($"{nameof(httpReq)} is null, unable to {callingThisMethod}", Indent: indent[2]);
                return null;
            }

            try
            {
                Debug.Log($"{callingThisMethod} >>> {nameof(GetBonesFileFromWebRequest)}", Indent: indent[2]);
                return GetBonesFileFromWebRequest(
                    Route: Route,
                    HttpReq: httpReq,
                    URI: uRI,
                    Proc: Proc,
                    CallingMethod: CallingMethod);
            }
            catch (WebException x)
            {
                TryUpdateJwtToken(x, x.Is403Exception(), CallingMethod: CallingMethod);

                if (x.Is403Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.Forbidden.DisplayString()} for {callingThisMethod} via route {uRI}");
                    return Retry
                        ? await Handle403Exception(x, async ()
                            => await GetBonesFileFromFromRouteAsync(
                                Route: Route,
                                Proc: Proc,
                                Parameters: Parameters,
                                Retry: false,
                                CallingMethod: CallingMethod)
                            )
                        : null
                        ;
                }
                Debug.CheckNah($"{callingThisMethod} >>> {x.GetType().ToStringWithGenerics()}.{x.Status.ToStringWithNum()}", Indent: indent[2]);
                throw new WebException(Route.Failed($"receiving", nameof(HttpWebResponse), uRI, thisMethod), x, x.Status, x.Response);
            }
            catch (Exception x)
            {
                Route.ErrorFailed("receiving", nameof(HttpWebResponse), uRI, x, thisMethod);
            }
            Debug.CheckNah($"{callingThisMethod} fell through catch", Indent: indent[2]);
            return null;
        }

        [RegisterAsyncMethodForDebug(false)]
        [RegisterAsyncMethodForDebug(false, typeof(string))]
        [RegisterAsyncMethodForDebug(false, typeof(SaveBonesJSON))]
        [RegisterAsyncMethodForDebug(false, typeof(BonesSpec))]
        [RegisterAsyncMethodForDebug(false, typeof(BonesStats))]
        [RegisterAsyncMethodForDebug(false, typeof(ModRecordSet))]
        private IEnumerable<T> GetEnumerableFromWebRequest<T>(
            Route Route,
            HttpWebRequest HttpReq,
            string URI,
            Func<T, T> ProcEach = null,
            [CallerMemberName] string CallingMethod = ""
            )
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(Route), Route.Value),
                    Debug.Arg(nameof(HttpReq), HttpReq.GetNullString()),
                    Debug.Arg(nameof(URI), URI),
                    Debug.Arg(nameof(ProcEach), ProcEach.GetNullString()),
                    Debug.Arg(nameof(CallingMethod), CallingMethod),
                });

            try
            {
                HttpStatusCode statusCode = default;
                string result = null;
                if (!TryGetResultAndStatus(
                    HttpReq: HttpReq,
                    Route: Route,
                    URI: URI,
                    StatusCodeCallback: sc => statusCode = sc,
                    ResultCallback: r => result = r))
                    return Enumerable.Empty<T>();

                // bool noContent = false;
                Debug.Log(nameof(statusCode), Indent: indent[2]);
                if (statusCode == HttpStatusCode.OK)
                {
                    Debug.Log(nameof(JArray), Indent: indent[2]);
                    try
                    {
                        if (JArray.Parse(result) is JArray jArray)
                        {
                            try
                            {
                                Debug.Log(nameof(jArray.ToObject), Indent: indent[2]);
                                var output = jArray.ToObject<T[]>().IteratorSafe();

                                Debug.Log($"Have a {nameof(result)}", Indent: indent[2]);
                                // Utils.Log(jArray);

                                if (ProcEach == null)
                                {
                                    Debug.CheckYeh(nameof(output), Indent: indent[1]);
                                    return output;
                                }

                                Debug.CheckYeh(nameof(output), Indent: indent[1]);
                                return output.Select(ProcEach);
                            }
                            catch (Exception x)
                            {
                                Utils.Error($"{CallingMethod} failed to deserialize {nameof(jArray)} to {typeof(T[])}", x);
                            }
                        }
                        else
                        {
                            Utils.Warn($"{CallingMethod} received unexpected data from {ToString()}" +
                                $" - {statusCode.DisplayString()} - {result}");
                        }
                    }
                    catch (Exception x)
                    {
                        Utils.Error($"{CallingMethod} received unexpected data from {ToString()}" +
                            $" - {statusCode.DisplayString()} - {result}", x);
                    }
                }
                else
                if (statusCode == HttpStatusCode.NoContent)
                {
                    Debug.CheckYeh(statusCode.ToString(), Indent: indent[1]);
                    // Utils.Log($"{4.Indent()}No Content");
                    // noContent = true;
                }
                else
                {
                    Debug.CheckYeh(statusCode.ToString(), Indent: indent[1]);
                    Utils.Warn($"{CallingMethod} received unexpected status code from {ToString()}" +
                        $" - {statusCode.DisplayString()}");
                }
                /*if (!noContent)
                    Utils.Log($"{4.Indent()}Failed");*/
            }
            catch (WebException x)
            {
                if (!HandleTimeoutWebException(x, URI, GetTimeout()))
                    throw new WebException(Route.Failed($"receiving", nameof(HttpWebResponse), URI), x, x.Status, x.Response);
            }
            catch (Exception x)
            {
                Route.ErrorFailed($"receiving", nameof(HttpWebResponse), URI, x);
            }
            Debug.CheckNah($"Fell through catch!", Indent: indent[1]);
            return Enumerable.Empty<T>();
        }

        [RegisterAsyncMethodForDebug(false)]
        [RegisterAsyncMethodForDebug(false, typeof(string))]
        [RegisterAsyncMethodForDebug(false, typeof(SaveBonesJSON))]
        [RegisterAsyncMethodForDebug(false, typeof(BonesSpec))]
        [RegisterAsyncMethodForDebug(false, typeof(BonesStats))]
        [RegisterAsyncMethodForDebug(false, typeof(ModRecordSet))]
        private async Task<IEnumerable<T>> GetEnumerableFromRouteAsync<T>(
            Route Route,
            Action<StreamWriter> ProcBody = null,
            Func<T, T> ProcEach = null,
            RouteParam[] Parameters = null, 
            bool Retry = true,
            [CallerMemberName] string CallingMethod = ""
            )
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(Route), Route.Value),
                    Debug.Arg(nameof(ProcBody), ProcBody.GetNullString()),
                    Debug.Arg(nameof(ProcEach), ProcEach.GetNullString()),
                    Debug.Arg(nameof(Parameters), Parameters?.Length ?? -1),
                    Debug.Arg(nameof(CallingMethod), CallingMethod),
                });

            string thisMethod = nameof(GetEnumerableFromRouteAsync);
            string callingThisMethod = $"{CallingMethod} -> {thisMethod}";
            if (!IsRunning)
            {
                Debug.CheckNah($"{nameof(Host)} is not running, unable to {callingThisMethod}", Indent: indent[2]);
                return Enumerable.Empty<T>();
            }

            if (!await CheckRegisterUserAsync())
            {
                Debug.CheckNah($"{nameof(Host)} has no registered user, unable to {callingThisMethod}", Indent: indent[2]);
                return Enumerable.Empty<T>();
            }

            string uRI = null;
            HttpWebRequest httpReq = null;
            try
            {
                Debug.Log($"{callingThisMethod} >>> {nameof(CreateWebRequest)}", Indent: indent[2]);
                httpReq = CreateWebRequest(
                    Route: Route,
                    Proc: ProcBody,
                    URI: out uRI,
                    RouteParams: Parameters);
            }
            catch (Exception x)
            {
                Route.ErrorFailed("creating", nameof(HttpWebRequest), uRI, x);
                return Enumerable.Empty<T>();
            }

            if (httpReq == null)
            {
                Debug.CheckNah($"{nameof(httpReq)} is null, unable to {callingThisMethod}", Indent: indent[2]);
                return Enumerable.Empty<T>();
            }

            try
            {
                Debug.Log($"{callingThisMethod} >>> {nameof(GetEnumerableFromWebRequest)}", Indent: indent[2]);
                return GetEnumerableFromWebRequest(
                    Route: Route,
                    HttpReq: httpReq,
                    URI: uRI,
                    ProcEach: ProcEach,
                    CallingMethod: CallingMethod);
            }
            catch (WebException x)
            {
                TryUpdateJwtToken(x, x.Is403Exception(), CallingMethod: CallingMethod);

                if (x.Is403Exception())
                {
                    Utils.Warn($"{nameof(Host)} {Name} got {HttpStatusCode.Forbidden.DisplayString()} for {callingThisMethod} via route {uRI}");
                    return Retry
                        ? await Handle403Exception(x, async ()
                            => await GetEnumerableFromRouteAsync(
                                Route: Route,
                                ProcBody: ProcBody,
                                ProcEach: ProcEach,
                                Parameters: Parameters,
                                Retry: false,
                                CallingMethod: CallingMethod)
                            )
                        : Enumerable.Empty<T>()
                        ;
                }
                Debug.CheckNah($"{callingThisMethod} >>> {x.GetType().ToStringWithGenerics()}.{x.Status.ToStringWithNum()}", Indent: indent[2]);
                throw new WebException(Route.Failed($"receiving", nameof(HttpWebResponse), uRI, thisMethod), x, x.Status, x.Response);
            }
            catch (Exception x)
            {
                Route.ErrorFailed("receiving", nameof(HttpWebResponse), uRI, x, thisMethod);
            }
            Debug.CheckNah($"{callingThisMethod} fell through catch", Indent: indent[2]);
            return Enumerable.Empty<T>();
        }

        private async Task<IEnumerable<string>> GetBonesIDsAsync()
            => await GetEnumerableFromRouteAsync<string>(Routes.BonesIDs)
            ;

        public override async Task<IEnumerable<string>> ListBonesIDsAsync()
        {
            lock (_BonesIDCacheLock)
            {
                BonesIDCache ??= new();
                if (!BonesIDCache.IsNullOrEmpty())
                    return BonesIDCache;
            }

            IEnumerable<string> bonesIDs = null;
            try
            {
                bonesIDs = await GetBonesIDsAsync();
            }
            catch (Exception x)
            {
                Utils.Warn($"{nameof(ListBonesIDs)} failed to {nameof(GetBonesIDsAsync)}", x);
            }

            lock (_BonesIDCacheLock)
            {
                ClearBonesIDCache();
                BonesIDCache.AddRange(bonesIDs.IteratorSafe());
                return BonesIDCache;
            }
        }

        private async Task<IEnumerable<SaveBonesJSON>> GetSaveBonesJSONsAsync()
        {
            string thisMethod = nameof(GetSaveBonesJSONsAsync);
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(BonesIDCache), BonesIDCache.GetNullString()),
                });

            var bonesJSONs = await GetEnumerableFromRouteAsync<SaveBonesJSON>(
                Route: Routes.BonesInfos,
                Parameters: new RouteParam[1]
                {
                    new(nameof(UserID), UserID),
                });

            Debug.LogJson(nameof(bonesJSONs), bonesJSONs, Indent: indent[2]);

            IEnumerable<string> distinctIDs = null;
            try
            {
                static string getID(SaveBonesJSON BonesJSON)
                    => BonesJSON.ID
                    ;

                distinctIDs = bonesJSONs.Select(getID).Distinct();
            }
            catch (Exception x)
            {
                Debug.CheckNah($"{thisMethod} encountered {x.TypeStringWithGenerics()} trying to Select(b => b.ID).Distinct()", Indent: indent[1]);
                return bonesJSONs;
            }
            if (distinctIDs == null)
            {
                Debug.CheckNah($"{thisMethod} got null {nameof(distinctIDs)} after Select(b => b.ID).Distinct()", Indent: indent[1]);
            }
            lock (_BonesIDCacheLock)
            {
                ClearBonesIDCache();
                try
                {
                    BonesIDCache.AddRange(distinctIDs);
                }
                catch (Exception x)
                {
                    BonesIDCache = new();
                    BonesIDCache.AddRange(distinctIDs);
                    Debug.YehNah($"{thisMethod} encountered {x.TypeStringWithGenerics()} trying to {nameof(BonesIDCache)}.{nameof(BonesIDCache.AddRange)}", Indent: indent[1]);
                }
                Debug.Arg(nameof(BonesIDCache), BonesIDCache.GetNullString()).Log(Indent: indent[2]);
                // Debug.LogJson(bonesJSONs, Indent: indent[2]);
                return bonesJSONs;
            }
        }

        public async Task<IEnumerable<SaveBonesInfo>> GetSaveBonesInfosAsync()
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(Indent: indent[1]);

            var saveBonesInfos = new List<SaveBonesInfo>();
            // Utils.Log($"{2.Indent()}{nameof(GetSaveBonesInfosAsync)}");
            var bonesJSONs = (await GetSaveBonesJSONsAsync()).IteratorSafe();
            foreach (var bonesJSON in bonesJSONs)
            {
                if (saveBonesInfos.Any(bonesInfo => bonesInfo.ID == bonesJSON.ID))
                    continue;

                saveBonesInfos.Add(bonesJSON.GetInfoWithSource(this));
            }

            return saveBonesInfos;
        }

        public override async Task<IEnumerable<SaveBonesInfo>> ListBonesInfosAsync()
            => await GetSaveBonesInfosAsync()
            ;

        private async Task<IEnumerable<BonesSpec>> GetBonesSpecsAsync()
            => await GetEnumerableFromRouteAsync<BonesSpec>(Routes.BonesSpecs)
            ;

        public override async Task<IEnumerable<BonesSpec>> ListBonesSpecsAsync()
            => await GetBonesSpecsAsync()
            ;

        private async Task<IEnumerable<ModRecordSet>> GetModConfigsAsync()
            => await GetEnumerableFromRouteAsync<ModRecordSet>(Routes.BonesModConfigs)
            ;

        public override async Task<IEnumerable<ModRecordSet>> ListModConfigsAsync()
            => await GetModConfigsAsync()
            ;

        public override async Task<IEnumerable<string>> GetBonesIDsMatchingSpecAsync(BonesSpec PlayerSpec)
            => await GetEnumerableFromRouteAsync<string>(
                Route: Routes.BonesIDsMatchingSpec,
                ProcBody: async sw => await sw.WriteJsonObjectAsync(new { PlayerSpec }))
            ;

        public override async Task<IEnumerable<ModRecordSet>> GetModRecordsMatchingSpecAsync(BonesSpec PlayerSpec)
            => await GetEnumerableFromRouteAsync<ModRecordSet>(
                Route: Routes.BonesModConfigsMatchingSpec,
                ProcBody: async sw => await sw.WriteJsonObjectAsync(new { PlayerSpec }))
            ;

        #endregion

        public virtual Host Vomit(
            bool ForceName = false,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = "",
            params object[] Parameters
            )
            => (Host)IVomitable.Vomit(
                Object: this,
                ForceName: ForceName,
                Indent: Indent,
                CallingMethod: CallingMethod,
                Parameters: Parameters)
            ;

        public static implicit operator string(Host Host)
            => Host.ToString()
            ;
    }
}
