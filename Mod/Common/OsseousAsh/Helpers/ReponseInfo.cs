using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Text;

namespace UD_Bones_Folder.Mod.OsseousAsh
{
    public struct ResponseInfo : IPooled<ResponseInfo>
    {
        #region Pooled

        private static ConcurrentBag<ResponseInfo> UnusedPool => IPooled<ResponseInfo>.UnusedPool;

        private bool Pooled;

        bool IPooled.Pooled { readonly get => Pooled; set => Pooled = value; }

        public static ResponseInfo Get()
        {
            lock (UnusedPool)
            {
                if (!UnusedPool.TryTake(out var result))
                    result = new() { Pooled = true };

                return result.Reuse();
            }
        }

        private ResponseInfo Reuse()
        {
            if (!Pooled)
                throw new Exception($"Attempt to reuse {nameof(ResponseInfo)} not in pool");

            Pooled = false;
            return this;
        }

        public void OnDispose()
        {
            Host = null;
            StatusCode = default;
            Success = false;
            Message = null;
            WantTimer = false;
            Cancel = false;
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

        public static ResponseInfo Get(
            Host Host,
            HttpStatusCode StatusCode,
            bool Success,
            string Message,
            bool WantTimer
            )
        {
            var responseInfo = Get();

            responseInfo.Host = Host;
            responseInfo.StatusCode = StatusCode;
            responseInfo.Success = Success;
            responseInfo.Message = Message;
            responseInfo.WantTimer = WantTimer;

            return responseInfo;
        }

        public static ResponseInfo Get(
            Host Host,
            HttpStatusCode StatusCode,
            bool Success,
            string Message
            )
            => Get(Host, StatusCode, Success, Message, false)
            ;

        public static ResponseInfo Get(
            Host Host,
            HttpStatusCode StatusCode,
            bool Success
            )
            => Get(Host, StatusCode, Success, null)
            ;

        public static ResponseInfo Get(
            Host Host,
            bool Success,
            string Message
            )
            => Get(Host, default, Success, Message)
            ;

        public static ResponseInfo Get(
            Host Host,
            bool Success
            )
            => Get(Host, Success, null)
            ;

        public static ResponseInfo Get(
            Host Host,
            bool Success,
            bool WantTimer
            )
            => Get(Host, default, Success, null, WantTimer)
            ;

        #endregion
        #endregion

        public Host Host;
        public HttpStatusCode StatusCode;
        public bool Success;
        public string Message;
        public bool WantTimer;
        public bool Cancel;

        public readonly string AppendStatusCodeNumber()
            => StatusCode > (HttpStatusCode)default
            ? $"{(int)StatusCode}"
            : null
            ;

        public readonly string AppendFailureMessage()
            => !Success
            ? $" -{(AppendStatusCodeNumber() is string statusCode ? $" [{statusCode}]" : null)} {Message ?? "Unkown"}"
            : null
            ;
    }
}
