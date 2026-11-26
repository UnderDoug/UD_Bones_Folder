using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

using Newtonsoft.Json.Linq;

namespace UD_Bones_Folder.Mod.BonesSystem
{
    public interface IBonesFile : IBonesElement
    {
        string FileName { get; }

        string Extension { get; }

        public string GetFileName() => $"{FileName}.{Extension}";

        public Task BeforeAfterWrite(Func<Task> EitherSideOf)
            => (EitherSideOf?.Invoke() ?? Task.CompletedTask)
            ;

        public Task WriteToFileAsync(string FilePath);
    }

    public interface IBonesFile<T> : IBonesFile where T : class, IBonesFile<T>, new()
    {
        public T FromJToken(JToken JToken);
    }
}
