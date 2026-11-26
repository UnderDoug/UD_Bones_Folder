using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using UD_Bones_Folder.Mod.Logging;

namespace UD_Bones_Folder.Mod
{
    [JsonObject(MemberSerialization.OptOut)]
    [JsonConverter(typeof(BonesStat.JsonConverter))]
    [Serializable]
    public class BonesStat : BasePooled<BonesStat>
    {
        #region Pooled Getters

        public static BonesStat Get(
            string UserID,
            int Value
            )
        {
            var bonesStat = Get();
            bonesStat.UserID = UserID;
            bonesStat.Value = Value;
            return bonesStat;
        }

        public static BonesStat Get(
            Guid UserID,
            int Value
            )
            => Get(UserID.ToString(), Value)
            ;

        public static BonesStat Get(JToken JToken)
            => Get(JToken[nameof(UserID)].ToObject<string>(), JToken[nameof(Value)].ToObject<int>())
            ;

        #endregion

        [HasRegisterMethodForDebug]
        public class JsonConverter : JsonConverter<BonesStat>
        {
            [RegisterMethodForDebug(false)]
            public override BonesStat ReadJson(
                JsonReader Reader,
                Type ObjectType,
                BonesStat ExistingValue,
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

                if (!HasExistingValue
                    || ExistingValue == null)
                    ExistingValue = Get();

                Serializer.Populate(Reader, ExistingValue);
                return ExistingValue;
            }

            [RegisterMethodForDebug(false)]
            public override void WriteJson(
                JsonWriter Writer,
                BonesStat Value,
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

                Serializer.Serialize(Writer, Value);
            }
        }

        public string UserID;
        public int Value;

        public BonesStat Clone()
            => Get(
                UserID: UserID,
                Value: Value)
            ;


        public bool SameAs(BonesStat Other)
            => UserID == Other?.UserID
            ;

        public BonesStat Increment()
        {
            Value++;
            return this;
        }

        public override string ToString()
            => $"\"{nameof(UserID)}\": \"{UserID}\", \"{nameof(Value)}\": \"{Value}\""
            ;

        public override void OnDispose()
        {
            UserID = null;
            Value = 0;
        }

        public static implicit operator KeyValuePair<string, int>(BonesStat BonesStat)
            => new(BonesStat?.UserID, BonesStat?.Value ?? 0)
            ;

        public static implicit operator BonesStat(KeyValuePair<string, int> Pair)
            => Get(Pair.Key, Pair.Value)
            ;
    }
}
