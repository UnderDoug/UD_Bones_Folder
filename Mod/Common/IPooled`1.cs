using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;

using Newtonsoft.Json;

namespace UD_Bones_Folder.Mod
{
    public interface IPooled : IDisposable
    {
        [JsonIgnore]
        protected bool Pooled { get; set; }

        protected virtual void Reuse()
        {
            if (!Pooled)
                throw new Exception($"Attempt to reuse {GetType()?.ToStringWithGenerics()} not in pool");

            Pooled = false;
        }

        void OnDispose();
    }

    public interface IPooled<T>
        : IPooled
        where T
        : IPooled<T>
        , new()
    {
        [JsonIgnore]
        protected static readonly ConcurrentBag<T> UnusedPool = new();

        public static T Get()
        {
            lock (UnusedPool)
            {
                if (!UnusedPool.TryTake(out var result))
                    result = new() { Pooled = true };

                result.Reuse();
                return result;
            }
        }
    }
}
