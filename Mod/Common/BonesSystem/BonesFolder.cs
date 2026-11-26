using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

using XRL;
using XRL.Core;

using IOPath = Platform.IO.Path;
using IODirectory = Platform.IO.Directory;
using File = Platform.IO.File;
using FileInfo = Platform.IO.FileInfo;
using Stream = System.IO.Stream;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UD_Bones_Folder.Mod.OsseousAsh;
using UD_Bones_Folder.Mod.Serialization;
using UD_Bones_Folder.Mod.BonesSystem.BonesSource;
using XRL.Collections;
using ConsoleLib.Console;
using UD_Bones_Folder.Mod.Logging;

namespace UD_Bones_Folder.Mod.BonesSystem
{
    [HasRegisterMethodForDebug]
    public class BonesFolder : BaseBonesSource
    {
        public static string BonesFileName => "LunarRegent";
        public static string BonesInfoName => $"{BonesFileName}.json";
        public static string BonesSavGzName => $"{BonesFileName}.sav.gz";
        public static string BonesSavGzBakName => $"{BonesSavGzName}.bak";

        public static string BonesJSONFileName => $"{BonesManager.BonesInfoName}.{BonesManager.JsonExt}";
        public static string BonesSpecFileName => $"{BonesManager.BonesSpecName}.{BonesManager.JsonExt}";
        public static string BonesStatsFileName => $"{BonesManager.BonesStatsName}.{BonesManager.JsonExt}";
        public static string ModConfigFileName => $"{BonesManager.ModConfigName}.{BonesManager.JsonExt}";

        private readonly IBonesSource.SourceType _Type;
        public override IBonesSource.SourceType Type => _Type;

        private readonly string _Path;
        public string Path => _Path;

        public override string SourceID => Path;
        public override string DisplayName => $"{Type.Tag()} {SanitizePathForDisplay(SourceID)}";
        public override IRenderable Icon
            => new Renderable(
                Tile: "items/sw_data_disc.bmp",
                ColorString: $"&y",
                TileColor: $"&y",
                DetailColor: Type.GetColor()?[0] ?? 'r')
            ;

        public override bool CanLoad => true;
        public override bool CanSave => true;
        public override string BlurbDisplayName => Type != IBonesSource.SourceType.None
            ? $"a {Type.Tag(false)} folder"
            : IBonesSource.DefaultBlurbDisplayName
            ;
        public override string BlurbSavedVerb => Type != IBonesSource.SourceType.None
            ? "saved to"
            : IBonesSource.DefaultBlurbSavedVerb
            ;

        public virtual bool IsPreferredLocation
            => Options.PreferredBonesFolderForSave == IBonesSource.SourceType.None
            || Options.PreferredBonesFolderForSave == Type
            ;

        public BonesFolder(IBonesSource.SourceType Type, string Path)
        {
            _Type = Type;
            _Path = EnsureExists(Path);
        }

        public override string ToString()
            => SanitizePathForDisplay(SourceID)
            ;

        public static string SanitizePathForDisplay(string Path)
            => DataManager.SanitizePathForDisplay(Path)
            ;

        public static IEnumerable<string> GetInfoFilePathsFor(string BonesID)
        {
            yield return IOPath.Combine(BonesID, BonesJSONFileName);
            yield return IOPath.Combine(BonesID, BonesSpecFileName);
            yield return IOPath.Combine(BonesID, BonesStatsFileName);
            yield return IOPath.Combine(BonesID, ModConfigFileName);
        }

        public static string GetSavGzFilePathFor(string BonesID)
            => IOPath.Combine(BonesID, BonesSavGzName)
            ;

        public bool Exists(string Directory)
            => !Path.IsNullOrEmpty()
            && IODirectory.Exists(IOPath.Combine(Path, Directory))
            ;

        public bool Exists()
            => Exists(null)
            ;

        public static string EnsureExists(string Path)
        {
            try
            {
                if (Path.IsNullOrEmpty())
                    throw new ArgumentNullException(nameof(Path), "Cannot ensure empty path exists.");

                if (!Path.StartsWith(BonesPile.SavePath))
                    throw new ArgumentOutOfRangeException(nameof(Path), $"Cannot ensure path outside of {nameof(BonesPile.SavePath)} ({SanitizePathForDisplay(BonesPile.SavePath)}) exists.");

                if (IODirectory.Exists(Path))
                    return Path;

                IODirectory.CreateDirectory(Path);

                return Path;
            }
            catch (Exception x)
            {
                Utils.Error(x);
                return null;
            }
        }

        public string EnsureExists()
            => EnsureExists(Path)
            ;

        public string CombinePath(params string[] Paths)
            => IOPath.Combine(Path, IOPath.Combine(Paths))
            ;

        internal static async Task<bool> FileExistsAsync(string FilePath)
            => await File.ExistsAsync(FilePath)
            ;

        internal static bool FileExists(string FilePath)
            => FileExistsAsync(FilePath).WaitResult()
            ;

        public async Task<bool> FileExistsAsync(string BonesID, string FileName)
            => await FileExistsAsync(CombinePath(BonesID, FileName))
            ;

        public bool FileExists(string BonesID, string FileName)
            => FileExistsAsync(BonesID, FileName)
                .WaitResult()
            ;

        public virtual string GetBonesDirectory(string BonesID)
            => CombinePath(BonesID)
            ;

        public virtual bool HasBonesDirectory(string BonesID)
            => Exists(BonesID)
            ;

        public virtual string EnsureBonesDirectory(string BonesID)
            => EnsureExists(GetBonesDirectory(BonesID))
            ;

        public virtual IEnumerable<string> GetFullInfoFilePathsFor(string BonesID)
            => GetInfoFilePathsFor(BonesID).Select(fp => CombinePath(fp))
            ;

        public virtual string GetFullSavGzFilePathFor(string BonesID)
            => CombinePath(BonesID, BonesSavGzName)
            ;

        public async Task<IEnumerable<string>> EnumerateFilesAsync(string Directory = null)
            => await IODirectory.EnumerateFilesAsync(CombinePath(Directory))
            ;

        public static async Task<long> GetDirectorySizeAsync(string Directory, Predicate<string> Where = null)
            => IODirectory.Exists(Directory)
            ? (await IODirectory.EnumerateFilesAsync(Directory))
                .Where(f => Where?.Invoke(f) is not false)
                .Aggregate(0L, Utils.FileSizeAggregator)
            : 0L
            ;

        public void Delete(string Directory)
        {
            if (Directory.IsNullOrEmpty())
                return;

            IODirectory.Delete(CombinePath(Directory));
        }

        public void DeleteFile(string FilePath)
        {
            if (FilePath.IsNullOrEmpty())
                return;

            File.Delete(CombinePath(FilePath));
        }

        public async Task<long> GetBonesDirectorySizeAsync(string BonesID, Predicate<string> Where = null)
            => await GetDirectorySizeAsync(GetBonesDirectory(BonesID), Where)
            ;

        public override bool HasInfo(string BonesID)
        {
            if (!HasBonesDirectory(BonesID))
                return false;

            return FileExists(BonesID, BonesJSONFileName)
                && FileExists(BonesID, BonesSpecFileName)
                && FileExists(BonesID, BonesStatsFileName)
                && FileExists(BonesID, ModConfigFileName)
                ;
        }

        public override bool HasSavGz(string BonesID)
        {
            if (!HasBonesDirectory(BonesID))
                return false;

            return FileExists(BonesID, BonesSavGzName);
        }

        public virtual bool HasSavGzBak(string BonesID)
        {
            if (!HasBonesDirectory(BonesID))
                return false;

            return FileExists(BonesID, $"{BonesSavGzName}.bak");
        }

        public override bool IsBonesBlocked(string BonesID)
        {
            Utils.WarnOnce($"{GetType().ToStringWithGenerics()} blocking {nameof(SaveBonesInfo)} is not currently supported.", new NotImplementedException());
            return false;
        }

        protected virtual async Task<T> LoadFileAsync<T>(
            string BonesID,
            string FileName,
            Predicate<string> OnlyIfBonesID,
            Func<string, Task<T>> ProcFilePathAsync,
            string FailedMessage = null,
            bool DeleteIfEmpty = true
            )
        {
            try
            {
                if (IOPath.GetFileNameWithoutExtension(Path).EqualsNoCase("mods")
                    || IOPath.GetFileNameWithoutExtension(Path).EqualsNoCase("textures"))
                    return default;

                if (OnlyIfBonesID?.Invoke(BonesID) is not false)
                    return await ProcFilePathAsync.Invoke(CombinePath(BonesID, FileName));
                else
                if (!FailedMessage.IsNullOrEmpty())
                    Utils.Warn(FailedMessage);

                if (DeleteIfEmpty
                    && (await EnumerateFilesAsync(BonesID)).IsNullOrEmpty())
                {
                    try
                    {
                        IODirectory.Delete(GetBonesDirectory(BonesID));
                    }
                    catch (Exception x)
                    {
                        Utils.Warn(x);
                    }
                }
            }
            catch (ThreadInterruptedException x)
            {
                Utils.Warn($"Loading File {FileName} for {{{BonesID}}}", x);
            }
            catch (Exception x)
            {
                Utils.Warn(x);
            }
            return default;
        }

        protected virtual async Task<SaveBonesJSON> LoadJSONAsync(string BonesID)
            => await LoadFileAsync(
                BonesID: BonesID,
                FileName: BonesJSONFileName,
                OnlyIfBonesID: HasInfo,
                ProcFilePathAsync: filePath => SaveBonesJSON.GetAsync(filePath),
                FailedMessage: $"Weird bones directory with no {BonesJSONFileName} file present: {SanitizePathForDisplay(GetBonesDirectory(BonesID))}")
            ;

        public override SaveBonesInfo LoadInfo(string BonesID)
            => LoadInfoAsync(BonesID)
                .WaitResult()
            ;

        public override async Task<SaveBonesInfo> LoadInfoAsync(string BonesID)
        {
            try
            {
                if (await LoadJSONAsync(BonesID) is SaveBonesJSON bonesJSON)
                {
                    return SaveBonesJSON.GetInfoFrom(
                        BonesJSON: bonesJSON,
                        BonesSource: this);
                }
            }
            catch (ThreadInterruptedException x)
            {
                throw new ThreadInterruptedException($"Loading BonesInfo for {{{BonesID}}}", x);
            }
            catch (Exception x)
            {
                Utils.Warn(x);
            }
            return null;
        }

        public override async Task<IEnumerable<SaveBonesInfo>> LoadInfosAsync(IEnumerable<string> BonesIDs = null)
            => (await ListBonesIDsAsync())
                .Select(LoadInfo)
            ;

        public override async Task<BonesSpec> LoadSpecAsync(string BonesID)
        {
            try
            {
                return await LoadFileAsync(
                    BonesID: BonesID,
                    FileName: BonesSpecFileName,
                    OnlyIfBonesID: HasInfo,
                    ProcFilePathAsync: filePath => BonesSpec.GetAsync(filePath),
                    FailedMessage: $"Weird bones directory with no {BonesSpecFileName} file present: {SanitizePathForDisplay(GetBonesDirectory(BonesID))}")
                ;
            }
            catch (ThreadInterruptedException x)
            {
                throw new ThreadInterruptedException($"Loading BonesSpec for {{{BonesID}}}", x);
            }
            catch (Exception x)
            {
                Utils.Warn(x);
            }
            return null;
        }

        public override async Task<BonesStats> LoadStatsAsync(string BonesID)
        {
            try
            {
                return await LoadFileAsync(
                    BonesID: BonesID,
                    FileName: BonesStatsFileName,
                    OnlyIfBonesID: HasInfo,
                    ProcFilePathAsync: filePath => BonesStats.GetAsync(filePath),
                    FailedMessage: $"Weird bones directory with no {BonesStatsFileName} file present: {SanitizePathForDisplay(GetBonesDirectory(BonesID))}")
                ;
            }
            catch (ThreadInterruptedException x)
            {
                throw new ThreadInterruptedException($"Loading BonesStats for {{{BonesID}}}", x);
            }
            catch (Exception x)
            {
                Utils.Warn(x);
            }
            return null;
        }

        public override async Task<ModRecordSet> LoadModConfigAsync(string BonesID)
        {
            try
            {
                return await LoadFileAsync(
                    BonesID: BonesID,
                    FileName: ModConfigFileName,
                    OnlyIfBonesID: HasInfo,
                    ProcFilePathAsync: filePath => ModRecordSet.GetAsync(filePath),
                    FailedMessage: $"Weird bones directory with no {ModConfigFileName} file present: {SanitizePathForDisplay(GetBonesDirectory(BonesID))}")
                ;
            }
            catch (ThreadInterruptedException x)
            {
                throw new ThreadInterruptedException($"Loading ModConfig for {{{BonesID}}}", x);
            }
            catch (Exception x)
            {
                Utils.Warn(x);
            }
            return null;
        }

        protected virtual async Task<BonesSavGz> GetSaveGzAsync(string BonesID, bool DeleteDirectoryIfEmpty = true)
            => await LoadFileAsync(
                BonesID: BonesID,
                FileName: BonesSavGzName,
                OnlyIfBonesID: HasInfo,
                ProcFilePathAsync: filePath => BonesSavGz.GetAsync(BonesID, filePath),
                FailedMessage: $"Weird bones directory with no {BonesSavGzName} file present: {SanitizePathForDisplay(GetBonesDirectory(BonesID))}")
            ;

        public override async Task<BonesSavGz> LoadSavGzAsync(string BonesID)
            => await GetSaveGzAsync(BonesID)
            ;

        public static async Task<ActionResult> SafeWriteBonesFileAsync<T>(
            string Path,
            T BonesFile,
            bool RequireExisting,
            Func<Func<Task>, Task> BeforeAfterWrite = null
            )
            where T : IBonesFile
        {
            var result = ActionResult.GetFailed();
            var fileName = BonesFile.GetFileName();
            bool madeBak = false;

            if (fileName.IsNullOrEmpty())
                return result.SetMessage($"Attempted to safe write {nameof(BonesFile)} ({BonesFile?.GetType()?.ToStringWithGenerics() ?? "MISSING_BONES_FILE"}) to null {nameof(fileName)}");

            if (Path.IsNullOrEmpty())
                return result.SetMessage($"Attempted to safe write {nameof(BonesFile)} ({fileName}) to null {nameof(Path)}");

            string filePath = IOPath.Combine(Path, fileName);
            string filePathBak = $"{filePath}.bak";

            try
            {
                if (!RequireExisting
                    || await FileExistsAsync(filePath))
                {
                    if (!RequireExisting)
                        EnsureExists(Path);

                    if (await FileExistsAsync(filePath)
                        && !await FileExistsAsync(filePathBak))
                    {
                        try
                        {
                            File.Copy(filePath, filePathBak);
                            madeBak = true;
                        }
                        catch (Exception x)
                        {
                            Utils.Warn($"Failed to make backup of {filePath}", x);
                        }
                    }

                    BeforeAfterWrite ??= BonesFile.BeforeAfterWrite;
                    await BeforeAfterWrite(() => BonesFile.WriteToFileAsync(filePath));
                    return result
                        .SetMessage($"{nameof(BonesFile)} ({fileName}) written{(madeBak ? $" (backup created)" : null)}")
                        .SetSuccess();
                }
                else
                {
                    Utils.Warn($"Attempted to safe write {nameof(BonesFile)} ({fileName}) to without existing file to overwrite.");
                }
            }
            catch (ThreadInterruptedException x)
            {
                string warning = $"Failed saving BonesSavGz for {{{BonesFile?.ID ?? "MISSING_ID"}}}";
                Utils.Warn(warning, x);
                result = result.SetCaught(x).AppendMessage(warning);

                if (madeBak
                    && await FileExistsAsync(filePathBak))
                {
                    try
                    {
                        File.Copy(filePathBak, filePath);
                        madeBak = true;
                    }
                    catch (Exception x2)
                    {
                        Utils.Warn($"Failed to restore backup of {filePath}", x2);
                    }
                }
            }
            catch (Exception x)
            {
                Utils.Warn(x);
                result = result.SetCaught(x);
                if (madeBak
                    && await FileExistsAsync(filePathBak))
                {
                    try
                    {
                        File.Copy(filePathBak, filePath);
                        madeBak = true;
                    }
                    catch (Exception x2)
                    {
                        Utils.Warn($"Failed to restore backup of {filePath}", x2);
                    }
                }
            }
            finally
            {
                if (madeBak
                    && await FileExistsAsync(filePathBak))
                {
                    File.Delete(filePathBak);
                }
            }
            return result;
        }

        public async Task<ActionResult> SafeWriteBonesFileAsync<T>(
            T BonesFile,
            bool RequireExisting
            )
            where T : IBonesFile
            => await SafeWriteBonesFileAsync(
                Path: CombinePath(BonesFile.ID),
                BonesFile: BonesFile,
                RequireExisting: RequireExisting,
                BeforeAfterWrite: BonesFile.BeforeAfterWrite)
            ;

        public async Task<ActionResult> SafeWriteBonesFileAsync<T>(T BonesFile)
            where T : IBonesFile
            => await SafeWriteBonesFileAsync(
                BonesFile: BonesFile,
                RequireExisting: false)
            ;

        public override async Task<ActionResult> IncrementStatAsync(string BonesID, string StatName)
        {
            var result = ActionResult.GetFailed();
            try
            {
                using var bonesStats = await LoadStatsAsync(BonesID);

                if (bonesStats == null)
                    return result.SetMessage($"{nameof(bonesStats)} is null");

                var userID = Configuration.Instance?.ID ?? Guid.Empty;
                bool success = false;
                if (!success
                    && bonesStats.IncrementMethodByByName.TryGetValue(StatName, out var incrementMethod))
                    success = incrementMethod.Invoke(userID);

                if (!success
                    && bonesStats.TryGetValue(StatName, out var statSet))
                    success = statSet.IncrementStat(userID);

                if (!success)
                    success = bonesStats.RequireSet(StatName).IncrementStat(userID);

                if (success)
                {
                    return result
                        .SetMessage($"{StatName} incremented")
                        .MergeWith(await SafeWriteBonesFileAsync(bonesStats, true));
                }
                else
                    Utils.Warn($"Failed to {nameof(IncrementStat)} {StatName ?? "NO_STAT_NAME"}");

            }
            catch (ThreadInterruptedException x)
            {
                string warning = $"Incrementing {nameof(BonesStats)} Stat {StatName} for {{{BonesID}}}";
                Utils.Warn(warning, x);
                result = result.SetCaught(x).AppendMessage(warning);
            }
            catch (Exception x)
            {
                Utils.Warn(x);
                result = result.SetCaught(x);
            }
            return result;
        }

        public override async Task<ActionResult> SaveInfoAsync(BonesRecord BonesRecord)
        {
            var result = ActionResult.GetFailed();
            try
            {
                if (BonesRecord == null)
                    return result.SetMessage($"{nameof(BonesRecord)} is null");

                using var writeBatch = PooledBatch<ActionResult>.GetWith(BonesRecord.YieldBonesFiles().Select(SafeWriteBonesFileAsync));

                try
                {
                    var batchResults = await writeBatch;

                    if (batchResults.All(r => r.Succeeded || r.Result.Type > ActionResult.ResultType.CompletedWithWarnings))
                        return result
                            .SetMessage($"{nameof(BonesRecord)} written")
                            .SetSuccess();

                    result.SetCompletedWithWarnings();
                    foreach ((int index, var batchResult) in batchResults.Index())
                    {
                        if (!batchResult.Failed)
                            result.MergeWith(batchResult.Result);
                        else
                            result.AppendMessage($"entry {index} failed due to {batchResult.Exception?.GetType().ToStringWithGenerics() ?? "MISSING_EXCEPTION"}")
                                .SetFailed();
                    }

                    return result;
                }
                catch (Exception x)
                {
                    Utils.Warn($"{nameof(writeBatch)} failed", x);
                }
            }
            catch (ThreadInterruptedException x)
            {
                string warning = $"Failed saving {nameof(BonesRecord)} for {{{BonesRecord?.BonesID ?? "MISSING_ID"}}}";
                Utils.Warn(warning, x);
                result = result.SetCaught(x).AppendMessage(warning);
            }
            catch (Exception x)
            {
                Utils.Warn(x);
                result.SetCaught(x);
            }
            return result;
        }

        public override async Task<ActionResult> SaveSavGzAsync(BonesSavGz BonesSavGz)
        {
            var result = ActionResult.GetFailed();
            if (BonesSavGz == null)
                return result.SetMessage($"{nameof(BonesSavGz)} is null");

            /*if (!HasInfo(BonesSavGz.ID))
                return result.SetMessage($"Missing {nameof(SaveBonesInfo)} for {{{BonesSavGz.ID}}}");*/

            string path = EnsureBonesDirectory(BonesSavGz.ID);
            string fileName = BonesSavGzName;

            string filePath = IOPath.Combine(path, fileName);
            string filePathBak = $"{filePath}.bak";

            bool madeBak = false;
            try
            {
                if (await FileExistsAsync(filePath)
                    && !await FileExistsAsync(filePathBak))
                {
                    try
                    {
                        File.Copy(filePath, filePathBak);
                        madeBak = true;
                    }
                    catch (Exception x)
                    {
                        Utils.Warn($"Failed to make backup of {filePath}", x);
                    }
                }

                await BonesSavGz.WriteToFileAsync(filePath);
                return result
                    .SetMessage($"{nameof(BonesSavGz)} written{(madeBak ? $" (backup created)" : null)}")
                    .SetSuccess();
            }
            catch (ThreadInterruptedException x)
            {
                string warning = $"Failed saving {nameof(BonesSavGz)} for {{{BonesSavGz?.ID ?? "MISSING_ID"}}}";
                Utils.Warn(warning, x);
                result = result.SetCaught(x).AppendMessage(warning);
                if (madeBak
                    && await FileExistsAsync(filePathBak))
                {
                    try
                    {
                        File.Copy(filePathBak, filePath);
                        madeBak = true;
                    }
                    catch (Exception x2)
                    {
                        Utils.Warn($"Failed to restore backup of {filePath}", x2);
                    }
                }
            }
            catch (Exception x)
            {
                Utils.Warn(x);
                result = result.SetCaught(x);
                if (madeBak
                    && await FileExistsAsync(filePathBak))
                {
                    try
                    {
                        File.Copy(filePathBak, filePath);
                        madeBak = true;
                    }
                    catch (Exception x2)
                    {
                        Utils.Warn($"Failed to restore backup of {filePath}", x2);
                    }
                }
            }
            finally
            {
                if (madeBak
                    && await FileExistsAsync(filePathBak))
                {
                    File.Delete(filePathBak);
                }
            }
            return result;
        }

        [RegisterAsyncMethodForDebug]
        public override async Task<ActionResult> SaveBonesAsync(BonesRecord BonesRecord, BonesSavGz BonesSavGz)
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(BonesRecord), BonesRecord.GetNullString()),
                    Debug.Arg(nameof(BonesSavGz), BonesSavGz.GetNullString()),
                });

            var result = ActionResult.GetFailed();
            try
            {
                using var writeBatch = PooledBatch<ActionResult>.GetWith(SaveInfoAsync(BonesRecord), SaveSavGzAsync(BonesSavGz));
                Debug.YehNah(nameof(writeBatch), writeBatch.Count, !writeBatch.IsNullOrEmpty(), Indent: indent[2]);
                try
                {
                    var batchResults = await writeBatch;
                    Debug.YehNah(nameof(batchResults), batchResults.Count, !batchResults.IsNullOrEmpty(), Indent: indent[2]);

                    if (batchResults.All(r => r.Succeeded || r.Result.Type > ActionResult.ResultType.CompletedWithWarnings))
                    {
                        Debug.CheckYeh($"All Succeeded", Indent: indent[2]);
                        return result
                            .SetMessage($"Bones written")
                            .SetSuccess();
                    }

                    result.SetCompletedWithWarnings();
                    foreach ((int index, var batchResult) in batchResults.Index())
                    {
                        if (!batchResult.Failed)
                            result.MergeWith(batchResult.Result);
                        else
                            result.AppendMessage($"entry {index} failed due to {batchResult.Exception?.GetType().ToStringWithGenerics() ?? "MISSING_EXCEPTION"}")
                                .SetFailed();
                    }

                    Debug.Log(nameof(result), result, Indent: indent[3]);
                    if (result.Type > ActionResult.ResultType.Failed)
                        Debug.YehNah($"Some Succeeded", Indent: indent[2]);
                    else
                        Debug.CheckYeh($"All Failed", Indent: indent[2]);

                    return result;
                }
                catch (Exception x)
                {
                    Utils.Warn($"{nameof(writeBatch)} failed", x);
                }
            }
            catch (ThreadInterruptedException x)
            {
                string warning = $"Failed saving Bones for {{{BonesRecord?.BonesID ?? BonesSavGz?.ID ?? "MISSING_ID"}}}";
                Utils.Warn(warning, x);
                result = result.SetCaught(x).AppendMessage(warning);
            }
            catch (Exception x)
            {
                Utils.Warn(x);
                result.SetCaught(x);
            }
            return result;
        }

        public virtual async Task<IEnumerable<ActionResult>> RestoreBackUpsAsync(string BonesID)
        {
            var results = new List<ActionResult>();
            foreach (var bakFileName in (await EnumerateFilesAsync(BonesID)).Where(fp => fp.EndsWith(".bak")))
            {
                var result = ActionResult.GetFailed();
                string fileName = bakFileName[..^4];
                if (FileExists(BonesID, bakFileName))
                {
                    try
                    {
                        await File.CopyAsync(CombinePath(BonesID, bakFileName), CombinePath(BonesID, fileName), overwrite: true);
                        result
                            .SetMessage($"restored {fileName} from backup")
                            .SetSuccess();
                    }
                    catch (Exception x)
                    {
                        Utils.Warn($"Failed to restore backup bones file \n{bakFileName}\"", x);
                        result
                            .AppendCaught(x)
                            .SetFailed();
                    }
                    results.Add(result);
                }
            }
            return results;
        }

        public virtual IEnumerable<ActionResult> RestoreBackUps(string BonesID)
            => RestoreBackUpsAsync(BonesID)
                .WaitResult()
            ;

        public override async Task<ActionResult> BlockBonesAsync(string BonesID)
        {
            Utils.WarnOnce($"{GetType().ToStringWithGenerics()}.{nameof(BlockBones)} is not currently supported.", new NotImplementedException());
            return await Task.Run(() => ActionResult.GetFailed().SetMessage("Unsupported"));
        }

        public override async Task<ActionResult> UnblockBonesAsync(string BonesID)
        {
            Utils.WarnOnce($"{GetType().ToStringWithGenerics()}.{nameof(UnblockBones)} is not currently supported.", new NotImplementedException());
            return await Task.Run(() => ActionResult.GetFailed().SetMessage("Unsupported"));
        }

        private async Task<ActionResult> DeleteInfoFileAsync(string FilePath)
        {
            var result = ActionResult.GetFailed();
            int attempts = 0;
            while (await FileExistsAsync(CombinePath(FilePath)))
            {
                try
                {
                    DeleteFile(FilePath);
                    return result
                        .SetMessage($"deleted /{FilePath}")
                        .SetSuccess();
                }
                catch (Exception x)
                {
                    if (attempts++ < 20)
                    {
                        Thread.Sleep(50);
                        continue;
                    }

                    Utils.Error($"Error deleting file {SanitizePathForDisplay(CombinePath(FilePath))}", x);
                    result = result.SetCaught(x);
                    break;
                }
            }
            return result;
        }

        public override async Task<ActionResult> DeleteInfoAsync(string BonesID)
        {
            var infoFilePaths = GetInfoFilePathsFor(BonesID);
            var result = ActionResult.GetFailed();
            using var deleteBatch = PooledBatch<ActionResult>.GetWith(infoFilePaths.Select(DeleteInfoFileAsync));
            try
            {
                var results = (await deleteBatch).Select(e => e.Result);
                result.SetSuccess();
                foreach (var subResult in results)
                    result.MergeWith(subResult);
            }
            catch (Exception x)
            {
                Utils.Error($"Failed to {nameof(DeleteInfoAsync)} for {nameof(BonesID)} {{{BonesID}}}", x);
                result
                    .AppendCaught(x)
                    .SetFailed();
            }
            return result;
        }

        public override async Task<ActionResult> DeleteSavGzAsync(string BonesID)
        {
            string savGzFilePath = GetSavGzFilePathFor(BonesID);
            int attempts = 0;
            var result = ActionResult.GetFailed();
            while (await FileExistsAsync(savGzFilePath))
            {
                try
                {
                    DeleteFile(savGzFilePath);
                    return result
                        .SetMessage($"deleted /{savGzFilePath}")
                        .SetSuccess();
                }
                catch (Exception x)
                {
                    if (attempts++ < 20)
                    {
                        Thread.Sleep(50);
                        continue;
                    }

                    Utils.Error($"Error deleting file {SanitizePathForDisplay(CombinePath(savGzFilePath))}", x);
                    result = result.SetCaught(x);
                    break;
                }
            }
            return result;
        }

        public override async Task<ActionResult> DeleteBonesAsync(string BonesID)
        {
            if (!HasBonesDirectory(BonesID))
                return ActionResult.GetSuccess()
                    .SetMessage($"No directory");

            var result = (await DeleteInfoAsync(BonesID))
                .MergeWith(await DeleteSavGzAsync(BonesID));

            if (HasBonesDirectory(BonesID))
            {
                string bonesDir = GetBonesDirectory(BonesID);
                int attempts = 0;
                while (Exists(bonesDir))
                {
                    try
                    {
                        Delete(BonesID);
                        break;
                    }
                    catch (Exception x)
                    {
                        if (attempts++ < 20)
                        {
                            Thread.Sleep(50);
                            continue;
                        }

                        Utils.Error($"Error deleting directory {SanitizePathForDisplay(bonesDir)}", x);
                        result.AppendCaught(x)
                            .SetCompletedWithWarnings();
                        break;
                    }
                }
            }
            if (!HasBonesDirectory(BonesID))
            {
                if (result.Type <= ActionResult.ResultType.Failed)
                    result.SetSuccess();
                else
                    result.SetCompletedWithWarnings();
            }
            return result;
        }

        public override async Task<IEnumerable<string>> ListBonesIDsAsync()
            => (await IODirectory.EnumerateDirectoriesAsync(Path))
                .Select(IOPath.GetFileNameWithoutExtension)
                .Where(HasBones)
            ;

        public override async Task<IEnumerable<SaveBonesInfo>> ListBonesInfosAsync()
            => (await ListBonesIDsAsync())
                .Select(LoadInfo)
                .Where(file => file != null)
            ;

        public override async Task<IEnumerable<BonesSpec>> ListBonesSpecsAsync()
            => (await ListBonesIDsAsync())
                .Select(LoadSpec)
                .Where(file => file != null)
            ;

        public override async Task<IEnumerable<ModRecordSet>> ListModConfigsAsync()
            => (await ListBonesIDsAsync())
                .Select(LoadModConfig)
                .Where(file => file != null)
            ;

        public override async Task<IEnumerable<string>> GetBonesIDsMatchingSpecAsync(BonesSpec PlayerSpec)
            => (await ListBonesSpecsAsync())
                .Where(bs => bs.IsWithinSpec(PlayerSpec))
                .Select(bs => bs.ID)
                .Where(file => file != null)
            ;

        public override async Task<IEnumerable<ModRecordSet>> GetModRecordsMatchingSpecAsync(BonesSpec PlayerSpec)
            => (await ListBonesSpecsAsync())
                .Where(bs => bs.IsWithinSpec(PlayerSpec))
                .Select(bs => LoadModConfig(bs.ID))
                .Where(file => file != null)
            ;
    }
}
