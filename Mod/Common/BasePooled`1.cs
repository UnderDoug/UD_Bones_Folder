using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;

using Newtonsoft.Json;

namespace UD_Bones_Folder.Mod
{
    public abstract class BasePooled<T>
        : IPooled<T>
        where T
        : BasePooled<T>
        , new()
    {
        [JsonIgnore]
        protected static readonly ConcurrentBag<T> UnusedPool = new();

        [NonSerialized]
        [JsonIgnore]
        protected bool Pooled;

        bool IPooled.Pooled { get => Pooled; set => Pooled = value; }

        protected BasePooled()
            : base()
        { }

        public static T Get()
        {
            lock (UnusedPool)
            {
                if (!UnusedPool.TryTake(out var result))
                    result = new() { Pooled = true };

                return result.Reuse();
            }
        }

        protected T Reuse()
        {
            if (!Pooled)
                throw new Exception($"Attempt to reuse {GetType()?.ToStringWithGenerics()} not in pool");

            Pooled = false;
            return (T)this;
        }

        public abstract void OnDispose();

        public void Dispose()
        {
            OnDispose();
            if (!Pooled)
            {
                Pooled = true;
                lock (UnusedPool)
                    UnusedPool.Add((T)this);
            }
        }
    }
}
