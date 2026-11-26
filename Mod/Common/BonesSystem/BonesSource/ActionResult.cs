using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;

namespace UD_Bones_Folder.Mod.BonesSystem.BonesSource
{
    public struct ActionResult : IPooled<ActionResult>
    {
        /// <summary>
        /// Indicates the general location from and to which the Bones Source will save and load bones.
        /// </summary>
        [Serializable]
        public enum ResultType
        {
            /// <summary>The action failed.</summary>
            /// <remarks><see langword="default"/> result.</remarks>
            Failed,

            /// <summary>The action completed but encountered issues.</summary>
            CompletedWithWarnings,

            /// <summary>The action is pending.</summary>
            Pending,

            /// <summary>The action was compeltely successful.</summary>
            Success,
        }
        
        #region Pooled

        private static ConcurrentBag<ActionResult> UnusedPool => IPooled<ActionResult>.UnusedPool;

        private bool Pooled;

        bool IPooled.Pooled { readonly get => Pooled; set => Pooled = value; }

        public static ActionResult Get(ResultType Type, string Message)
        {
            lock (UnusedPool)
            {
                if (!UnusedPool.TryTake(out var result))
                    result = new() { Pooled = true };

                return result.Reuse(Type, Message);
            }
        }

        private ActionResult Reuse(ResultType Type, string Message)
        {
            if (!Pooled)
                throw new Exception($"Attempt to reuse {nameof(ActionResult)} not in pool");

            Pooled = false;
            this.Type = Type;
            this.Message = Message;
            return this;
        }

        public void OnDispose()
        {
            Type = default;
            Message = null;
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

        public static ActionResult Get(ResultType Type)
            => Get(Type, null)
            ;

        public static ActionResult GetSuccess(string Message)
            => Get(ResultType.Success, Message)
            ;

        public static ActionResult GetSuccess()
            => GetSuccess(null)
            ;

        public static ActionResult GetPending(string Message)
            => Get(ResultType.Pending, Message)
            ;

        public static ActionResult GetPending()
            => GetPending(null)
            ;

        public static ActionResult GetFailed(string Message)
            => Get(ResultType.Failed, Message)
            ;

        public static ActionResult GetFailed()
            => GetFailed(null)
            ;

        #endregion
        #endregion

        public ResultType Type;
        public string Message;

        public static ResultType LeastSuccesful(ResultType TypeX, ResultType TypeY)
            => (ResultType)Math.Min((int)TypeX, (int)TypeY)
            ;

        public override readonly string ToString()
            => !Message.IsNullOrEmpty()
            ? Message
            : Type.ToString()
            ;

        public ActionResult SetMessage(string Message)
        {
            this.Message = Message;
            return this;
        }

        public ActionResult SetCaught(Exception X)
            => SetMessage($"Caught {X.GetType().ToStringWithGenerics()} during exection")
            ;

        public ActionResult AppendMessage(string Message)
        {
            if (!Message.IsNullOrEmpty())
            {
                if (!this.Message.IsNullOrEmpty())
                    this.Message += "; ";
                this.Message = Message;
            }
            return this;
        }

        public ActionResult AppendCaught(Exception X)
            => AppendMessage($"Caught {X.GetType().ToStringWithGenerics()} during exection")
            ;

        public ActionResult SetType(ResultType Type)
        {
            this.Type = Type;
            return this;
        }

        public ActionResult SetSuccess()
            => SetType(ResultType.Success)
            ;

        public ActionResult SetPending()
            => SetType(ResultType.CompletedWithWarnings)
            ;

        public ActionResult SetCompletedWithWarnings()
            => SetType(ResultType.CompletedWithWarnings)
            ;

        public ActionResult SetFailed()
            => SetType(ResultType.Failed)
            ;

        public ActionResult MergeWith(ActionResult Other)
        {
            if (Other == default)
                return this;

            AppendMessage(Other.Message);

            Type = LeastSuccesful(Type, Other.Type);

            return this;
        }

        public static implicit operator bool(ActionResult Operand)
            => Operand.Type > ResultType.Failed
            ;
    }
}
