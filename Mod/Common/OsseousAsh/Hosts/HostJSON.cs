using System;
using System.Runtime.CompilerServices;

using Newtonsoft.Json;

using UD_Bones_Folder.Mod.Logging;

namespace UD_Bones_Folder.Mod.OsseousAsh
{
    [JsonObject(MemberSerialization.OptIn)]
    [Serializable]
    public class HostJSON : BasePooled<HostJSON>, IVomitable<HostJSON>
    {
        #region Pooled Getters

        public static HostJSON Get(Host Host)
        {
            var hostJSON = Get();
            hostJSON.Name = Host.Name;
            hostJSON.Port = Host.Port;
            hostJSON.Encrypted = Host.Encrypted;
            hostJSON.TimeoutMS = Host.TimeoutMS;
            hostJSON.MaxUploadAttempts = Host.MaxUploadAttempts;
            hostJSON.Version = Host.Version;
            hostJSON.Enabled = Host.GetEnabledValueForMenu();
            hostJSON.JwtToken = Host.JwtToken;
            hostJSON.User = Host.User;
            return hostJSON;
        }

        public static HostJSON Get(User User)
        {
            var hostJSON = Get();
            hostJSON.User = User;
            return hostJSON;
        }

        #endregion

        [DoVomit]
        [JsonProperty]
        public string Name;

        [DoVomit]
        [JsonProperty]
        public int? Port;

        [DoVomit]
        [JsonProperty]
        public bool Encrypted;

        [DoVomit]
        [JsonProperty]
        public int TimeoutMS;

        [DoVomit]
        [JsonProperty]
        public int MaxUploadAttempts;

        [DoVomit]
        [JsonProperty]
        public int Version;

        [DoVomit]
        [JsonProperty]
        public bool Enabled;

        [DoVomit]
        [JsonProperty]
        public string JwtToken;

        [DoVomit]
        [JsonConverter(typeof(User.JsonConverter))]
        [JsonProperty]
        public User User;

        public static void CopyTo(
            HostJSON Source,
            ref Host Destination
            )
        {
            if (Source == null)
                return;

            if (Destination == null)
            {
                Destination = Host.GetFrom(Source);
                return;
            }

            Destination.Name = Source.Name;
            Destination.Port = Source.Port;
            Destination.Encrypted = Source.Encrypted;
            Destination.TimeoutMS = Source.TimeoutMS;
            Destination.Enabled = Source.Enabled;
            Destination.JwtToken = Source.JwtToken;
            Destination.User = Source.User;
        }

        public void CopyTo(ref Host Destination)
            => CopyTo(this, ref Destination)
            ;

        public static Host ToHost(HostJSON HostJSON)
            => Host.GetFrom(HostJSON)
            ;

        public Host ToHost()
            => ToHost(this)
            ;

        public static HostJSON GetFrom(Host Host)
            => Get(Host)
            ;

        public override void OnDispose()
        {
            Name = default;
            Port = default;
            Encrypted = default;
            TimeoutMS = default;
            MaxUploadAttempts = default;
            Version = default;
            Enabled = default;
            JwtToken = default;
            User = default;
        }

        public virtual HostJSON Vomit(
            bool ForceName = false,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = "",
            params object[] Parameters
            )
            => ((IVomitable<HostJSON>)this)?.Vomit(
                ForceName: ForceName,
                Indent: Indent,
                CallingMethod: CallingMethod,
                Parameters: Parameters)
            ;
    }
}
