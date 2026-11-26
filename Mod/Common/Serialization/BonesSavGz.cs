using System;
using System.Collections.Generic;
using System.Text;

using Stream = System.IO.Stream;
using MemoryStream = System.IO.MemoryStream;

using UD_Bones_Folder.Mod.BonesSystem;
using UD_Bones_Folder.Mod.Logging;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace UD_Bones_Folder.Mod.Serialization
{
    [HasRegisterMethodForDebug]
    public class BonesSavGz : BasePooled<BonesSavGz>, IBonesFile<BonesSavGz>, IDisposable
    {
        #region Pooled Getters

        public static BonesSavGz Get(string ID)
        {
            var bonesSavGz = Get();
            bonesSavGz.ID = ID;
            return bonesSavGz;
        }

        public static BonesSavGz Get(string ID, MemoryStream Stream)
        {
            var bonesSavGz = Get(ID);
            bonesSavGz.Stream = Stream;
            return bonesSavGz;
        }

        public static BonesSavGz Get(string ID, Stream Stream)
        {
            var bonesSavGz = Get(ID);
            Stream.CopyToAsync(bonesSavGz.Stream).Wait();
            Stream.Close();
            return bonesSavGz;
        }

        public static BonesSavGz Get(string ID, byte[] Data)
        {
            var bonesSavGz = Get(ID);
            bonesSavGz.Data = Data;
            return bonesSavGz;
        }

        public static async Task<BonesSavGz> GetAsync(string ID, string FilePath)
            => await Platform.IO.File.ExistsAsync(FilePath)
            ? Get(ID, await Platform.IO.File.OpenReadAsync(FilePath))
            : null
            ;

        #endregion

        public string FileName => BonesManager.SavGzName;
        public string Extension => BonesManager.SavGzExt;

        public string FileNameBak => $"{FileName}.bak";

        public string ID { get; set; }

        /// <summary>
        /// Intended for reading a bones file.
        /// </summary>
        public MemoryStream Stream;

        /// <summary>
        /// Intended for writing a bones file. 
        /// </summary>
        public byte[] Data;

        /// <summary>
        /// Able to read bytes from <see cref="Stream"/>.
        /// </summary>
        public bool CanRead => Stream != null
            ;

        /// <summary>
        /// Able to write bytes from <see cref="Data"/>.
        /// </summary>
        public bool CanWrite => Data != null
            ;

        public BonesSavGz()
            : base()
        { }

        public BonesSavGz SetID(string ID)
        {
            this.ID = ID;
            return this;
        }

        public BonesSavGz CopyTo(BonesSavGz Other)
        {
            Other ??= Get();
            Other.ID = ID;
            if (Stream != null)
            {
                Other.Stream = new MemoryStream((int)Stream.Length);
                Stream.CopyTo(Other.Stream);
            }
            if (Data != null)
            {
                Other.Data = new byte[Data.Length];
                Array.Copy(Data, Other.Data, Data.Length);
            }
            return Other;
        }

        public BonesSavGz Clone()
            => CopyTo(Get())
            ;

        [RegisterMethodForDebug(true)]
        public BonesSavGz EnsureSavable()
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(indent[1]);

            if (CanWrite)
            {
                Debug.CheckYeh(nameof(CanWrite), Indent: indent[2]);
                return this;
            }

            if (!CanRead)
            {
                Debug.CheckNah($"!{nameof(CanRead)}", nameof(InvalidOperationException), Indent: indent[2]);
                throw new InvalidOperationException($"{nameof(Data)} cannot be constructed from null {nameof(Stream)}");
            }

            Stream.Position = 0L;
            Data = Stream.GetAllBytes();
            Debug.CheckYeh($"{nameof(Stream)}.{nameof(Extensions.GetAllBytes)}", Indent: indent[2]);

            DisposeStream();
            return this;
        }

        public bool TryEnsureSavable()
        {
            try
            {
                EnsureSavable();
                return true;
            }
            catch (Exception x)
            {
                Utils.Error($"{nameof(BonesSavGz)} failed trying to {nameof(EnsureSavable)}", x);
                return false;
            }
        }

        [RegisterMethodForDebug(true)]
        public BonesSavGz EnsureLoadable()
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(indent[1]);

            if (CanRead)
            {
                Stream.Position = 0L;
                Debug.CheckYeh(nameof(CanRead), Indent: indent[2]);
                return this;
            }

            if (!CanWrite)
            {
                Debug.CheckNah($"!{nameof(CanWrite)}", nameof(InvalidOperationException), Indent: indent[2]);
                throw new InvalidOperationException($"{nameof(Stream)} cannot be constructed from null {nameof(Data)}");
            }

            Stream = new MemoryStream(Data);
            Debug.CheckYeh($"new {nameof(MemoryStream)}", Indent: indent[2]);

            DisposeData();
            return this;
        }

        public bool TryEnsureLoadable()
        {
            try
            {
                EnsureLoadable();
                return true;
            }
            catch (Exception x)
            {
                Utils.Error($"{nameof(BonesSavGz)} failed trying to {nameof(EnsureLoadable)}", x);
                return false;
            }
        }

        public async Task WriteToFileAsync(string FilePath)
            => await Platform.IO.File.WriteAllBytesAsync(FilePath, Data)
            ;

        protected void DisposeStream(bool Clear = false)
        {
            Stream?.Close();

            if (Clear)
                Stream?.Dispose();

            Stream = null;
        }

        protected void DisposeData(bool Clear = false)
        {
            if (Data != null
                && Clear)
                Array.Clear(Data, 0, Data.Length);
            Data = null;
        }

        public void OnDispose(bool Clear)
        {
            ID = null;
            DisposeStream(Clear: Clear);
            DisposeData(Clear: Clear);
        }

        public override void OnDispose()
        {
            OnDispose(false);
        }

        public BonesSavGz FromJToken(JToken JToken)
        {
            OnDispose();
            Data = JToken.ToObject<byte[]>();
            return this;
        }

        public static explicit operator Stream(BonesSavGz Operand)
            => Operand?.TryEnsureSavable() is true
            ? Operand.Stream
            : null
            ;

        public static explicit operator byte[](BonesSavGz Operand)
            => Operand?.TryEnsureLoadable() is true
            ? Operand.Data
            : null
            ;
    }
}
