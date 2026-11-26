using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Newtonsoft.Json;

using HarmonyLib;

using XRL;
using XRL.Collections;
using XRL.Wish;

using UD_Bones_Folder.Mod;
using static UD_Bones_Folder.Mod.Options;
using static UD_Bones_Folder.Mod.Const;
using static UD_Bones_Folder.Mod.Utils;
using System.Collections.Concurrent;

namespace UD_Bones_Folder.Mod.Logging
{
    [HasModSensitiveStaticCache]
    [HasGameBasedStaticCache]
    [HasWishCommand]
    public static class Debug
    {
        #region Debug Registration
        [RegistersMethodsForDebug]
        public static void doDebugRegistry(DebugMethodRegistry Registry)
            => Registry.RegisterEachTrue(
                Type: typeof(UD_Bones_Folder.Mod.Logging.Debug),
                Methods: new string[]
                {
                    nameof(LogCritical),
                });
        #endregion

        /*public class Batch : PooledList<Batch.Entry>
        {
            public abstract class Entry
            {
                public string Label;
                public object Value;
                public Indent Indent;
                public string CallingMethod;

                public Entry()
                { }

                public Entry(string Label, object Value, Indent Indent, [CallerMemberName] string CallingMethod = "")
                    : this()
                {
                    this.Label = Label;
                    this.Value = Value;
                    this.Indent = Indent;
                    this.CallingMethod = CallingMethod;
                }

                public Entry(string Message, Indent Indent, [CallerMemberName] string CallingMethod = "")
                    : this(null, Message, Indent, CallingMethod)
                { }
            }

            protected static ConcurrentBag<Batch> UnusedPool = new();

            private readonly string Channel = "";

            protected bool Pooled;

            public Batch()
            { }

            public Indent GetIndent(int Offset = 0)
                => new Indent(Channel, Offset)
                ;

            protected static Batch GetFromPool()
            {
                lock (UnusedPool)
                {
                    if (UnusedPool.TryTake(out var result)
                        // && result != null
                        )
                    {
                        result.Reuse();
                        return result;
                    }
                }
                return new Batch();
            }

            protected void Reuse()
            {
                if (!Pooled)
                    throw new Exception($"Attempt to reuse {GetType()?.ToStringWithGenerics() ?? nameof(Batch)} not in pool");

                Pooled = false;
            }

            public override void Dispose()
            {
                foreach (var entry in this)
                {
                    if (Do(entry.CallingMethod))
                    {
                        string output = Label;
                        if (!(Value?.ToString()).IsNullOrEmpty())
                        {
                            if (output != null)
                                output += ": ";

                            output += Value;
                        }

                        foreach (var line in (output?.Split(Environment.NewLine)).IteratorSafe())
                            UnityEngine.Debug.Log($"{Indent}{line}");

                        return Indent;
                    }
                }

                if (!Pooled)
                {
                    lock (UnusedPool)
                    {
                        base.Dispose();
                        Pooled = true;
                        UnusedPool.Add(this);
                    }
                }
            }
        }*/

        public static bool IsDevelopment => true;

        public static bool SilenceLogging = false;

        public static void SetSilenceLogging(bool Value)
        {
            SilenceLogging = Value;
        }

        public static bool GetSilenceLogging()
            => SilenceLogging
            ;

        public static void ToggleLogging()
        {
            SetSilenceLogging(!SilenceLogging);
        }

        public static DebugMethodRegistry DoDebugRegistry => DebugMethodRegistry.Instance;

        public static bool DoDebugSetting
            => (EnableLogging is not false) // true) for pre-options elements.
            && !SilenceLogging
            ;

        public static List<Type> DebugTypes = new()
        {
            typeof(UD_Bones_Folder.Mod.Logging.Debug),
            AccessTools.FirstInner(typeof(UD_Bones_Folder.Mod.Logging.Debug), t => t.Name.StartsWith($"<{nameof(Loggregrate)}")),
            typeof(UD_Bones_Folder.Mod.Logging.Debug.ArgPair),
            typeof(UD_Bones_Folder.Mod.Logging.Indent),
            typeof(UD_Bones_Folder.Mod.Logging.DebugMethodRegistry),
            typeof(UD_Bones_Folder.Mod.Logging.MethodRegistryEntry),
            typeof(UD_Bones_Folder.Mod.Logging.IVomitable<>),
        };

        public static string CallerString(Type CallingType, MethodBase CallingMethod)
            => $"{CallingType.Name}.{CallingMethod.Name}"
            ;

        public static string CallerSignatureString(Type CallingType, MethodBase CallingMethod)
            => CallerString(CallingType, CallingMethod) +
            "(" +
            CallingMethod
                ?.GetParameters()
                ?.Aggregate("", delegate (string a, ParameterInfo n)
                {
                    string paramType = n?.ParameterType?.Name ?? "null??";
                    return !a.IsNullOrEmpty()
                        ? a + ", " + paramType
                        : a + paramType;
                }) +
            ")"
            ;

        public static readonly object _IndentsByChannelLock = new();
        [ModSensitiveStaticCache(CreateEmptyInstance = true)]
        private static StringMap<Stack<Indent>> IndentsByChannel = new();

        private static string LastIndentChannel = "";

        public static Indent LastIndent
            => GetLastIndent(LastIndentChannel)
            ;

        public static Stack<Indent> GetIndents(string Channel)
        {
            lock (_IndentsByChannelLock)
            {
                return IndentsByChannel[Channel ?? ""] ??= new();
            }
        }

        public static Stack<Indent> GetIndents()
            => GetIndents(null)
            ;

        public static Indent GetLastIndent(string Channel)
            => !GetIndents(Channel).TryPeek(out var indent)
            ? GetNewIndent(Channel)
            : indent
            ;

        public static Indent GetNewIndent(string Channel, int Offset)
            => new(Channel, Offset)
            ;

        public static Indent GetNewIndent(string Channel)
            => GetNewIndent(Channel, 0)
            ;

        public static Indent GetNewIndent()
            => GetNewIndent(null, 0)
            ;

        public static bool HaveIndents(string Channel)
            => !GetIndents(Channel).IsNullOrEmpty()
            ;

        public static bool HaveIndents()
            => HaveIndents(null)
            ;

        public static void PushToIndents(string Channel, Indent Indent)
        {
            lock (_IndentsByChannelLock)
            {
                LastIndentChannel = Channel ?? "";
                GetIndents(LastIndentChannel).Push(Indent);
            }
        }

        public static void PushToIndents(Indent Indent)
            => PushToIndents(null, Indent)
            ;

        [GameBasedCacheInit]
        [ModSensitiveCacheInit]
        public static void InitIndents()
        {
            lock (_IndentsByChannelLock)
            {
                IndentsByChannel ??= new();
                IndentsByChannel.Clear();
                ResetIndents(ThisMod.ID);
                ResetIndents("");
            }
        }

        public static Stack<Indent> ResetIndents(string Channel)
        {
            lock (_IndentsByChannelLock)
            {
                while (!GetIndents(Channel).IsNullOrEmpty())
                    DiscardIndent(Channel);

                GetNewIndent(Channel);
                return GetIndents(Channel);
            }
        }

        public static Indent DiscardIndent(string Channel, Indent Indent)
        {
            lock (_IndentsByChannelLock)
            {
                do
                {
                    if (!GetIndents(Channel).TryPop(out var indent))
                        ResetIndents(Channel);

                    indent.Clear();
                }
                while (GetIndents(Channel).Contains(Indent));

                return GetLastIndent(Channel);
            }
        }

        public static Indent DiscardIndent(string Channel)
            => DiscardIndent(Channel, null)
            ;

        public static bool HasIndent(string Channel, Indent Indent)
            => GetIndents(Channel).Contains(Indent)
            ;

        public static bool HasIndent(Indent Indent, out string Channel)
        {
            lock (_IndentsByChannelLock)
            {
                Channel = null;
                foreach ((var channel, var indents) in IndentsByChannel)
                {
                    foreach (var indent in indents)
                    {
                        if (indent == Indent)
                        {
                            Channel = channel;
                            return true;
                        }
                    }
                }
                return false;
            }
        }

        public static bool Do([CallerMemberName] string CallingMethod = "")
            => DebugMethodRegistry.GetDoDebug(CallingMethod)
            ;

        public static string CallingTypeAndMethodNames(
            bool AppendSpace = false,
            bool IncludeSuperTypes = true,
            bool ConvertGenerics = false
            )
            => TryGetCallingTypeAndMethod(out Type declaringType, out MethodBase methodBase)
            ? CallChain(declaringType.GetTypeName(IncludeSuperTypes: IncludeSuperTypes, ConvertGenerics: ConvertGenerics), methodBase.Name) + (AppendSpace ? " " : "")
            : null
            ;

        public static string CallingMethodName(bool AppendSpace = false)
            => TryGetCallingTypeAndMethod(out _, out MethodBase methodBase)
            ? $"{methodBase.Name}{(AppendSpace ? " " : "")}"
            : null
            ;

        private static bool IsDebugFrame(this StackFrame Frame)
            => DebugTypes?.Any(t => t == Frame?.GetMethod()?.DeclaringType) is true
            ;

        private static bool IsNonDebugFrame(this StackFrame Frame)
            => !Frame.IsDebugFrame()
            ;

        private static bool TryGetCallingTypeAndMethod(
            this StackFrame Frame,
            out Type CallingType,
            out MethodBase CallingMethod
            )
            => (CallingType = (CallingMethod = Frame?.GetMethod())?.DeclaringType) != null
            ;

        public static bool TryGetCallingTypeAndMethod(out Type CallingType, out MethodBase CallingMethod)
        {
            CallingType = null;
            CallingMethod = null;
            try
            {
                return new StackTrace()
                        ?.GetFrames()
                        ?.FirstOrDefault(IsNonDebugFrame)
                        ?.TryGetCallingTypeAndMethod(out CallingType, out CallingMethod)
                    ?? false
                    ;
            }
            catch (Exception x)
            {
                MetricsManager.LogException(nameof(TryGetCallingTypeAndMethod), x, GAME_MOD_EXCEPTION);
            }
            return false;
        }

        public static ModInfo GetCallingMod(ModInfo Default = null)
            => TryGetCallingTypeAndMethod(out var type, out _)
            ? ModManager.GetMod(type.Assembly)
            : Default
            ;

        public static Indent LogCritical<T>(string Label, T Value, Indent Indent = null)
        {
            Indent ??= LastIndent;
            string output = Label;
            if (!(Value?.ToString()).IsNullOrEmpty())
            {
                if (output != null)
                    output += ": ";

                output += Value;
            }

            foreach (var line in (output?.Split(Environment.NewLine)).IteratorSafe())
                UnityEngine.Debug.Log($"{Indent}{line}");

            return Indent;
        }

        public static Indent LogCritical(string Message, Indent Indent = null)
            => LogCritical(
                Label: null,
                Value: Message,
                Indent: Indent)
            ;

        public static Indent Log<T>(
            string Label,
            T Value,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => Do(CallingMethod)
            ? LogCritical(
                Label: Label,
                Value: Value,
                Indent: Indent)
            : Indent
            ;

        public static Indent Log(
            string Message,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => Log(
                Label: null,
                Value: Message,
                Indent: Indent,
                CallingMethod: CallingMethod)
            ;

        public static Indent LogJson<T>(
            string Label,
            T Object,
            Formatting Formatting,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => Log(
                Label: Label,
                Value: JsonConvert.SerializeObject(Object, Formatting),
                Indent: Indent,
                CallingMethod: CallingMethod)
            ;

        public static Indent LogJson<T>(
            string Label,
            T Object,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => LogJson(
                Label: Label,
                Object: Object,
                Formatting: Formatting.Indented,
                Indent: Indent,
                CallingMethod: CallingMethod)
            ;

        public static Indent LogJson<T>(
            T Object,
            Formatting Formatting,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => LogJson(
                Label: null,
                Object: Object,
                Formatting: Formatting,
                Indent: Indent,
                CallingMethod: CallingMethod)
            ;

        public static Indent LogJson<T>(
            T Object,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => LogJson(
                Object: Object,
                Formatting: Formatting.Indented,
                Indent: Indent,
                CallingMethod: CallingMethod)
            ;

        public struct ArgPair : IDisposable
        {
            #region Pooled

            [JsonIgnore]
            private static readonly ConcurrentBag<ArgPair> UnusedPool = new();

            [JsonIgnore]
            private bool Pooled;

            public static ArgPair Get(string Name, object Value)
            {
                lock (UnusedPool)
                {
                    if (!UnusedPool.TryTake(out var result))
                        result = new() { Pooled = true };

                    return result.Reuse(Name, Value);
                }
            }

            private ArgPair Reuse(string Name, object Value)
            {
                if (!Pooled)
                    throw new Exception($"Attempt to reuse {GetType()?.ToStringWithGenerics()} not in pool");

                Pooled = false;
                this.Name = Name;
                this.Value = Value;
                return this;
            }

            public void Dispose()
            {
                Name = null;
                Value = null;

                if (!Pooled)
                {
                    Pooled = true;
                    lock (UnusedPool)
                        UnusedPool.Add(this);
                }
            }

            #endregion

            public static ArgPair Empty = default;

            private string Name;
            private object Value;

            public override readonly string ToString()
                => Name.IsNullOrEmpty() 
                ? Value?.ToString() 
                : $"{Name}: {Value}"
                ;

            public Indent Log(Indent Indent, bool Dispose = true, [CallerMemberName] string CallingMethod = "")
            {
                Debug.Log(Name, Value, Indent ?? LastIndent, CallingMethod);
                if (Dispose)
                    this.Dispose();
                return Indent;
            }

            public Indent Log(bool Dispose = true, [CallerMemberName] string CallingMethod = "")
                => Log(null, Dispose, CallingMethod)
                ;

            public Indent Log(int Offset, bool Dispose = true, [CallerMemberName] string CallingMethod = "")
                => Log(LastIndent[Offset], Dispose, CallingMethod)
                ;

            public override readonly bool Equals(object obj)
                => (obj is ArgPair argPairObj
                    && Equals(argPairObj))
                || base.Equals(obj)
                ;

            public readonly bool Equals(ArgPair Other)
            {
                if (Name != Other.Name)
                    return false;

                if ((Value != null) != (Other.Value != null))
                    return false;

                return Value == Other.Value;
            }

            public override readonly int GetHashCode()
                => (Name?.GetHashCode() ?? 0) ^ (Value?.GetHashCode() ?? 0)
                ;

            public static bool operator ==(ArgPair Operand1, ArgPair Operand2)
                => Operand1.Equals(Operand2)
                ;

            public static bool operator !=(ArgPair Operand1, ArgPair Operand2)
                => !(Operand1 == Operand2)
                ;
        }

        public static ArgPair Arg(string Name, object Value)
            => ArgPair.Get(Name, Value)
            ;

        public static ArgPair Arg(object Value)
            => Arg(null, Value)
            ;

        public static ArgPair ArgOut(string Name)
            => Arg($"out {Name}")
            ;

        public static ArgPair ArgRef(string Name, object Value)
            => Arg($"ref {Name}", Value)
            ;

        public static ArgPair ArgRef(string Name)
            => ArgRef($"ref {Name}", null)
            ;

        private static string ProcessArgPairs(ArgPair[] ArgPairs, bool Dispose = true)
        {
            try
            {
                return ArgPairs.IteratorSafe()
                    .Where(ap => ap != ArgPair.Empty)
                    .Select(ap => ap.ToString())
                    .Aggregate(
                        seed: (string)null,
                        func: CommaSpaceDelimitedAggregator);
            }
            finally
            {
                if (Dispose)
                    foreach (var argPair in ArgPairs)
                        argPair.Dispose();
            }
        }

        public static Indent LogTypeMethod(
            string MessageAfter,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = "",
            params ArgPair[] ArgPairs
            )
        {
            if (!DebugMethodRegistry.GetDoDebug(CallingMethod))
                return Indent;

            string output = "";
            if (ProcessArgPairs(ArgPairs) is string processedArgPairs)
                output += $"({processedArgPairs})";

            if (!MessageAfter.IsNullOrEmpty())
                output += $" {MessageAfter}";

            return Log($"{CallingTypeAndMethodNames(ConvertGenerics: true)}{output}", Indent, CallingMethod);
        }

        public static Indent LogTypeMethod(
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = "",
            params ArgPair[] ArgPairs
            )
            => LogTypeMethod(null, Indent, CallingMethod, ArgPairs)
            ;

        public static Indent LogMethod(
            string MessageAfter,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = "",
            params ArgPair[] ArgPairs
            )
        {
            if (!DebugMethodRegistry.GetDoDebug(CallingMethod))
                return Indent;

            string output = "";
            if (ProcessArgPairs(ArgPairs) is string processedArgPairs)
                output += $"({processedArgPairs})";

            if (!MessageAfter.IsNullOrEmpty())
                output += $" {MessageAfter}";

            return Log($"{CallingMethod}{output}", Indent, CallingMethod);
        }

        public static Indent LogMethod(
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = "",
            params ArgPair[] ArgPairs
            )
            => LogMethod(null, Indent, CallingMethod, ArgPairs)
            ;

        public static Indent LogArgs(
            string MessageBefore,
            string MessageAfter,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = "",
            params ArgPair[] ArgPairs
            )
        {
            string output = "";
            if (!MessageBefore.IsNullOrEmpty())
                output += MessageBefore;

            if (!ArgPairs.IsNullOrEmpty())
            {
                List<string> joinableArgs = ArgPairs.ToList()
                    ?.Where(ap => ap != ArgPair.Empty)
                    ?.ToList()
                    ?.ConvertAll(ap => ap.ToString())
                    ?.ToList();

                if (!joinableArgs.IsNullOrEmpty())
                    output += joinableArgs?.SafeJoin();
            }
            if (!MessageAfter.IsNullOrEmpty())
                output += MessageAfter;

            return Log(output, Indent, CallingMethod);
        }

        public static Indent LogArgs(
            string MessageBefore,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = "",
            params ArgPair[] ArgPairs
            )
            => LogArgs(MessageBefore, null, Indent, CallingMethod, ArgPairs)
            ;

        public static Indent YehNah(
            string Message,
            object Value,
            bool? Good = null,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
        {
            string append;
            if (Good != null)
            {
                if (!Good.GetValueOrDefault())
                    append = AppendCross("", ForLog: true);
                else
                    append = AppendTick("", ForLog: true);
            }
            else
                append = "[-] ";

            return Log(append + Message, Value, Indent, CallingMethod);
        }

        public static Indent YehNah(
            string Message,
            bool?Good = null,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => YehNah(Message, null, Good, Indent, CallingMethod)
            ;

        public static Indent CheckYeh(
            string Message,
            object Value,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => YehNah(Message, Value, true, Indent, CallingMethod)
            ;

        public static Indent CheckYeh(
            string Message,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => YehNah(Message, null, true, Indent, CallingMethod)
            ;

        public static Indent CheckNah(
            string Message,
            object Value,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => YehNah(Message, Value, false, Indent, CallingMethod)
            ;

        public static Indent CheckNah(
            string Message,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => YehNah(Message, null, false, Indent, CallingMethod)
            ;

        private static string SafeInvoke<T>(this Func<string, string> PostProc, Func<T, string> Proc, T Element, string NoArg)
        {
            string proc = Proc?.Invoke(Element)
                ?? Element?.ToString()
                ?? NoArg
                ;
            return PostProc?.Invoke(proc) ?? proc;
        }

        private static string SafeInvoke<T>(this Func<string, string> PostProc, T Element, string NoArg)
            => PostProc.SafeInvoke(null, Element, NoArg)
            ;

        public static Indent Loggregrate<T>(
            IEnumerable<T> Source,
            Func<T, string> Proc = null,
            string Empty = null,
            Func<string, string> PostProc = null,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => Source.IsNullOrEmpty()
            ? Log(
                Message: PostProc.SafeInvoke(Empty, Empty),
                Indent: Indent,
                CallingMethod: CallingMethod)
            : Source.Aggregate(
                seed: Indent,
                func: (a, n) => Log(
                    Message: PostProc.SafeInvoke(Proc, n, "NO_ELEMENT"),
                    Indent: a,
                    CallingMethod: CallingMethod))
            ;

        public static Indent LogTime(
            string Message,
            Stopwatch StopWatch,
            bool Stop = false,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
        {
            if (Stop)
                StopWatch.Stop();
            return Log(
                Label: Message ?? StopWatch.Elapsed.ValueUnits(),
                Value: !Message.IsNullOrEmpty() ? StopWatch.Elapsed.ValueUnits() : null,
                Indent: Indent,
                CallingMethod: CallingMethod);
        }

        public static Indent LogTimeStop(
            string Message,
            Stopwatch StopWatch,
            Indent Indent = null,
            [CallerMemberName] string CallingMethod = ""
            )
            => LogTime(Message, StopWatch, true, Indent, CallingMethod)
            ;

        public static void MetricsManager_LogCallingModError(object Message)
        {
            if (!TryGetFirstCallingModNot(ThisMod, out ModInfo callingMod))
                callingMod = ThisMod;

            MetricsManager.LogModError(callingMod, Message);
        }

        #region Extensions

        public static string GenericsString(this Type[] GenericTypes)
            => !GenericTypes.IsNullOrEmpty()
            ? "<" + 
                GenericTypes
                    ?.Select(t => t.ToStringWithGenerics())
                    ?.Aggregate("", CommaSpaceDelimitedAggregator) + 
                ">"
            : null
            ;

        public static string ParamsString(this ParameterInfo[] ParamTypes)
            => "(" + 
                ParamTypes
                    ?.Select(p => p.ParameterType.ToStringWithGenerics())
                    ?.Aggregate("", CommaSpaceDelimitedAggregator) + 
                ")"
            ;

        public static string MethodSignature<T>(
            this T MethodBase,
            bool IndicateNull = false
            )
            where T : MethodBase
        {
            if (MethodBase is null)
                return IndicateNull
                    ? "NULL_METHOD"
                    : null;

            string genericsString = null;
            if (!MethodBase.IsConstructor
                && !MethodBase.Name.StartsWith("get_")
                && !MethodBase.Name.StartsWith("set_")
                && MethodBase.IsGenericMethod)
                genericsString = MethodBase.GetGenericArguments().GenericsString();

            return MethodBase.Name +
                genericsString +
                MethodBase.GetParameters().ParamsString();
        }

        public static string GetTypeName(
            this Type Type,
            bool IncludeSuperTypes = false,
            bool IncludeNamespace = false,
            bool ConvertGenerics = true
            )
        {
            if (Type == null)
                return "NO_TYPE";

            string name = ConvertGenerics
                ? Type.ToStringWithGenerics()
                : Type.Name;

            if (IncludeSuperTypes)
            {
                var superType = Type;
                while (superType.DeclaringType != null
                    && superType != superType.DeclaringType)
                {
                    superType = superType.DeclaringType;
                    string superTypeName = ConvertGenerics
                        ? superType.ToStringWithGenerics()
                        : superType.Name;
                    name = CallChain(superTypeName, name);
                }
            }

            if (IncludeNamespace)
                return CallChain(Type.Namespace, name);

            return name;
        }

        public static string GetDeclaringTypeName(
            this MethodBase MethodBase,
            bool IncludeSuperTypes = false,
            bool IncludeNamespace = false
            )
            => MethodBase?.DeclaringType?.GetTypeName(IncludeSuperTypes, IncludeNamespace)
            ;

        public static bool IsSuperficiallyEquivalent<Tx, Ty>(this Tx X, Ty Y, bool TypeStrict = true)
            where Tx : MethodBase
            where Ty : MethodBase
        {
            if (X?.Name != Y?.Name)
                return false;

            if (!X.HasMatchingDeclaringType(Y, TypeStrict))
                return false;

            return Equals(X?.DeclaringType?.Assembly, Y?.DeclaringType?.Assembly);
        }

        public static bool HasMatchingGenerics<Tx, Ty>(this Tx X, Ty Y)
            where Tx : MethodBase
            where Ty : MethodBase
        {
            if (EitherNull(X, Y, out bool areEqual))
                return areEqual;

            if (X.ContainsGenericParameters != Y.ContainsGenericParameters)
                return false;

            if (X.IsConstructor
                || Y.IsConstructor)
                return X.IsConstructor == Y.IsConstructor;

            var xGenerics = X.GetGenericArguments();
            var yGenerics = Y.GetGenericArguments();

            return xGenerics.ElementsMatch(yGenerics);
        }

        public static bool HasMatchingParams<Tx, Ty>(this Tx X, Ty Y, bool TypeStrict = true)
            where Tx : MethodBase
            where Ty : MethodBase
        {
            if (EitherNull(X, Y, out bool areEqual))
                return areEqual;

            var xParams = X.GetParameters();
            var yParams = Y.GetParameters();

            return xParams.ParametersMatch(yParams, TypeStrict);
        }

        public static bool HasMatchingDeclaringType<Tx, Ty>(this Tx X, Ty Y, bool TypeStrict = true)
            where Tx : MethodBase
            where Ty : MethodBase
        {
            var xType = X?.DeclaringType;
            var yType = Y?.DeclaringType;

            if (EitherNull(xType, yType, out bool areEqual))
                return areEqual;

            if (TypeStrict &&
                xType != yType)
                return false;

            return xType.IsAssignableFrom(yType)
                || yType.IsAssignableFrom(xType)
                ;
        }

        #endregion

        /*
         * 
         * Wishes!
         * 
         */

    }
}
