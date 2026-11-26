using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

using ConsoleLib.Console;

using Newtonsoft.Json;

using Platform.IO;

using Qud.UI;

using UD_Bones_Folder.Mod.BonesSystem;
using UD_Bones_Folder.Mod.Logging;
using UD_Bones_Folder.Mod.OsseousAsh;

using UnityEngine;
using UnityEngine.UI;

using XRL;
using XRL.CharacterBuilds;
using XRL.CharacterBuilds.UI;
using XRL.Collections;
using XRL.Language;
using XRL.UI;
using XRL.UI.Framework;
using XRL.World.Parts;

using static XRL.World.Parts.UD_Bones_LunarRegentAnnouncer;

using Event = XRL.UI.Framework.Event;

using Debug = UD_Bones_Folder.Mod.Logging.Debug;
using XRL.World.Text;

namespace UD_Bones_Folder.Mod.UI
{
    [HasRegisterMethodForDebug]
    [HasModSensitiveStaticCache]
    [HasManageBonesPickOptionsDelegate]
    [UIView(BONES_MANAGEMENT_WINDOW_ID, NavCategory = "Menu", UICanvas = "SaveManagement", UICanvasHost = 1)]
    public class BonesManagement : SingletonWindowBase<BonesManagement>, ControlManager.IControllerChangedEvent
    {
        public enum VisibilityModes
        {
            Allowed,
            Blocked,
            All,
        }
        public enum SourceModes
        {
            File,
            Mod,
            Online,
            All,
        }

        // [ModSensitiveStaticCache(CreateEmptyInstance = true)]
        internal static List<ManageBonesPickOptionsDelegateEntry> ManageBonesPickOptionsDelegates;

        public const string BONES_MANAGEMENT_WINDOW_ID = "UD_BonesFolder_BonesManagement";

        public const string CMD_ACCEPT = "Accept";
        public const string CMD_DELETE = "CmdDelete";
        public const string CMD_INSERT = "CmdInsert";
        public const string CMD_OPTION = "CmdOptions";

        public const string CMD_HELP = "CmdHelp"; // just for testing.

        public static MenuOption BACK_BUTTON => EmbarkBuilderOverlayWindow.BackMenuOption;

        public static List<MenuOption> MenuBarOptions = new List<MenuOption>
        {
        };

        public static bool WishContext;


        private List<SaveBonesInfo> _SaveBonesInfoCache;
        private List<SaveBonesInfo> SaveBonesInfoCache
        {
            get
            {
                if (_SaveBonesInfoCache == null)
                {
                    if (BonesManager.GetSaveBonesInfoAsync(
                            Where: IsBonesToShow,
                            IncludeBlocked: IncludeBlocked,
                            NoBonesPlaceholder: SaveBonesInfo.DummyBonesInfo(VisibilityMode, BonesPile.BonesFolderCache.GetValue(IBonesSource.SourceType.Synced) ?? BonesPile.DummyFolder)
                        ).WaitResult() is IEnumerable<SaveBonesInfo> bonesInfos
                    && bonesInfos.OrderBy(bones => bones, SaveBonesInfo.SaveBonesInfoComparerDescending).AsEnumerable() is IEnumerable<SaveBonesInfo> orderedBonesInfos)
                    _SaveBonesInfoCache = new(orderedBonesInfos);
                }
                return _SaveBonesInfoCache;
            }
        }

        public bool IgnoreCache = false;

        public SaveBonesInfo Preselected;

        public Image Background;

        public FrameworkScroller LegendBar;

        public FrameworkScroller AllBonesMenuBar;

        public FrameworkScroller BonesScroller;

        protected List<FrameworkDataElement> Bones;

        public EmbarkBuilderModuleBackButton BackButton;

        public TaskCompletionSource<SaveBonesInfo> CompletionSource;

        public NavigationContext MainNavContext = new();

        public ScrollContext<NavigationContext> MidHorizNav = new();

        private bool SelectFirst = true;

        public bool WasInScroller;

        public VisibilityModes VisibilityMode = VisibilityModes.Allowed;
        public SourceModes SourceMode = SourceModes.All;

        private bool IncludeBlocked => VisibilityMode > VisibilityModes.Allowed;

        public static bool Printed = false;

        protected bool MoveAllBonesMenuBar;
        protected bool MoveLegendBar;

        public Dictionary<SaveManagementRow, GameObject> SelectionChoiceLocationBox = new();

        protected static void InitializeWithUIManager()
        {
            if (instance == null)
            {
                try
                {
                    var bonesManagementWindow = UIManager
                        .createWindow(
                            name: BONES_MANAGEMENT_WINDOW_ID,
                            scriptType: typeof(BonesManagement)
                        ) as BonesManagement;

                    bonesManagementWindow.Init();
                    bonesManagementWindow.name = "Bones Management";
                }
                catch (Exception x)
                {
                    Utils.Error(new NullReferenceException($"{nameof(UIManager)} didn't like creating a {nameof(BonesManagement)} window", x));
                }
            }
            if (instance == null)
                Utils.Error($"{nameof(BonesManagement)} window failed to initialize", new NullReferenceException($"{nameof(instance)} must not be null"));
        }

        public static bool CheckInit()
        {
            if (instance == null)
                InitializeWithUIManager();

            return instance != null;
        }

        public override void Init()
        {
            base.Init();
            if (Instantiate(SaveManagement.instance.gameObject) is not GameObject saveManagementObject)
                throw new Exception($"Failed to get {nameof(SaveManagement)} game object for cloning.");

            BonesScroller = Instantiate(SaveManagement.instance.savesScroller);
            if (BonesScroller != null)
            {
                SetParentTransform(BonesScroller);

                Background = BonesScroller.gameObject.AddComponent<Image>();
                Background.color = SaveManagement.instance?.background?.color ?? The.Color.Black;
                Background.material = SaveManagement.instance?.background?.material;
            }
            else
                Utils.Error($"{nameof(BonesManagement)}.{nameof(Init)}", new NullReferenceException($"{nameof(BonesScroller)} must not be null"));

            BackButton = Instantiate(SaveManagement.instance.backButton);
            if (BackButton != null)
                SetParentTransform(BackButton);
            else
                Utils.Error($"{nameof(BonesManagement)}.{nameof(Init)}", new NullReferenceException($"{nameof(BackButton)} must not be null"));

            if (BonesScroller.GetComponentsInChildren<FrameworkScroller>() is FrameworkScroller[] frameworkScrollers
                && frameworkScrollers.Length > 1)
                LegendBar = frameworkScrollers[1];

            if (BonesScroller.GetComponentsInChildren<UITextSkin>() is UITextSkin[] uITextSkins)
                foreach (var uITextSkin in uITextSkins)
                    if (uITextSkin.name == "header")
                        uITextSkin.SetText("{{W|MANAGE BONES}}");
            
            AllBonesMenuBar = Instantiate(LegendBar);

            LegendBar.gameObject.name = nameof(LegendBar);
            AllBonesMenuBar.gameObject.name = nameof(AllBonesMenuBar);

            if (AllBonesMenuBar.GetComponent<RectTransform>() is RectTransform allBonesRectTransform
                && BonesScroller.transform.parent is RectTransform bonesScrollerParentRectTransform
                && LegendBar.GetComponent<RectTransform>() is RectTransform legendRectTransform)
            {
                allBonesRectTransform.anchoredPosition = legendRectTransform.anchoredPosition;
                allBonesRectTransform.position = legendRectTransform.position;
                allBonesRectTransform.localPosition = legendRectTransform.localPosition;
                allBonesRectTransform.offsetMin = legendRectTransform.offsetMin;
                allBonesRectTransform.offsetMax = legendRectTransform.offsetMax;

                float legendBarPreferredWidth = -2f;
                float legendBarMinHeight = -2f;
                foreach (var layoutElement in legendRectTransform.GetComponents<LayoutElement>())
                {
                    if (layoutElement.gameObject.name == nameof(LegendBar))
                    {
                        legendBarMinHeight = layoutElement.minHeight;
                        legendBarPreferredWidth = layoutElement.preferredWidth;
                        break;
                    }

                }

                if (legendBarPreferredWidth != -2f)
                {
                    foreach (var layoutElement in allBonesRectTransform.GetComponents<LayoutElement>())
                    {
                        if (layoutElement.gameObject.name == nameof(AllBonesMenuBar))
                        {
                            layoutElement.minHeight = legendBarMinHeight;
                            layoutElement.preferredWidth = legendBarPreferredWidth;
                            break;
                        }
                    }
                }
            }

            SetParentTransform(AllBonesMenuBar, LegendBar.transform.parent);
            AllBonesMenuBar.transform.SetAsLastSibling();

            LegendBar.transform.SetAsLastSibling();

            LegendBar.gameObject.name = nameof(LegendBar);
            AllBonesMenuBar.gameObject.name = nameof(AllBonesMenuBar);
        }


        [ModSensitiveCacheInit]
        [RegisterMethodForDebug(true)]
        private static void CacheManageBonesPickOptionDataDelegates()
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(indent[1]);

            if (!ManageBonesPickOptionsDelegates.IsNullOrEmpty())
            {
                Debug.CheckNah($"{nameof(ManageBonesPickOptionsDelegates)}", $"already cached", Indent: indent[2]);
                return;
            }

            Debug.Log($"Filling {nameof(ManageBonesPickOptionsDelegates)}", Indent: indent[2]);
            ManageBonesPickOptionsDelegates = new();
            foreach (var delegateMethod in ModManager.GetMethodsWithAttribute(typeof(ManageBonesPickOptionsDelegateAttribute), typeof(HasManageBonesPickOptionsDelegateAttribute)))
            {
                var attribute = delegateMethod.GetCustomAttribute<ManageBonesPickOptionsDelegateAttribute>();

                var modInfo = ModManager.GetMod(delegateMethod?.DeclaringType?.Assembly)
                    ?? Utils.ThisMod;

                if (ManageBonesPickOptionsDelegateEntry.TryCreate(
                    DelegateMethod: delegateMethod,
                    DelegateEntry: out ManageBonesPickOptionsDelegateEntry delegateEntry,
                    ModInfo: modInfo))
                {
                    ManageBonesPickOptionsDelegates.Add(delegateEntry);
                    Debug.CheckYeh($"Cached", delegateMethod?.MethodSignature() ?? "MISSING_METHOD", Indent: indent[3]);
                }
                else
                    Debug.CheckNah($"Cached", delegateMethod?.MethodSignature() ?? "MISSING_METHOD", Indent: indent[3]);
            }
        }

        [RegisterMethodForDebug(false)]
        internal static void InvokeManageBonesPickOptionsDelegates(SaveBonesInfo BonesInfo, ref CascadablePickOptionDataSetAsync<SaveBonesInfo> Options)
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(indent[1]);

            if (ManageBonesPickOptionsDelegates.IsNullOrEmpty())
                CacheManageBonesPickOptionDataDelegates();

            foreach (var manageBonesPickOptionsDelegateEntry in ManageBonesPickOptionsDelegates.IteratorSafe())
                manageBonesPickOptionsDelegateEntry.ProcessManageBonesPickOptions.Invoke(BonesInfo, ref Options);
        }

        [ManageBonesPickOptionsDelegate]
        [RegisterMethodForDebug(false)]
        public static void NativeBonesManagementOptions(SaveBonesInfo BonesInfo, ref CascadablePickOptionDataSetAsync<SaveBonesInfo> Options)
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(BonesInfo), BonesInfo.GetNullString()),
                    Debug.Arg(nameof(Options), Options.GetNullString()),
                });

            int priority = 1;
            Debug.Log($"Add View ({priority * 5})", Indent: indent[2]);
            Options.Add(new CascadablePickOptionDataAsync<SaveBonesInfo>
            {
                Text = "View stats",
                Priority = priority++ * 5, // 5
                Icon = BonesInfo.StatsIcon,
                Hotkey = 's',
                Callback = SaveBonesInfo.ShowBlurbAsync,
            });
            Debug.Log($"Add Manage Mods ({priority * 5})", Indent: indent[2]);
            Options.Add(new CascadablePickOptionDataAsync<SaveBonesInfo>
            {
                Text = "Manage relative mod configuration",
                Priority = priority++ * 5, // 10
                Icon = SaveBonesInfo.ManageConfigIcon,
                Hotkey = 'm',
                Callback = SaveBonesInfo.AskRestoreModsAsync,
            });

            // Upload Bones -> ServerUtils.OnlineBonesManagementOptions

            // Download Bones -> ServerUtils.OnlineBonesManagementOptions

            Debug.Log($"Add Toggle Block ({priority * 5})", Indent: indent[2]);
            bool isBlocked = BonesInfo.IsBlocked;
            Debug.YehNah(nameof(isBlocked), Good: isBlocked, Indent: indent[3]);
            Options.Add(new CascadablePickOptionDataAsync<SaveBonesInfo>
            {
                Text = $"{(!isBlocked ? "Block" : "Unblock")}{(!isBlocked ? null : " (currently unsupported)")}",
                Priority = priority++ * 5, // 15
                Icon = !isBlocked ? SaveBonesInfo.UnavailableModsIcon : SaveBonesInfo.YesAvailableModsIcon,
                Hotkey = 'b',
                Callback = SaveBonesInfo.BlockUnblockAsync,
            });

            // Report Bones -> ServerUtils.OnlineBonesManagementOptions

            Debug.Log($"Add Cremate? ({priority * 5})", Indent: indent[2]);
            bool isCrematable = BonesInfo.IsCrematable;
            Debug.YehNah(nameof(BonesInfo.IsCrematable), Good: isCrematable, Indent: indent[3]);
            int crematePriority = priority++ * 5;
            if (BonesInfo.IsCrematable)
            {
                Options.Add(new CascadablePickOptionDataAsync<SaveBonesInfo>
                {
                    Text = "Cremate",
                    Priority = crematePriority, // 20
                    Icon = new Renderable(
                        Tile: "Mutations/spontaneous_combustion.bmp",
                        ColorString: "&R",
                        TileColor: "&R",
                        DetailColor: 'K'),
                    Hotkey = 'c',
                    Callback = PerformDelete,
                });
            }
        }

        [ManageBonesPickOptionsDelegate]
        [RegisterMethodForDebug(false)]
        public static void DebugBonesManagementOptions(SaveBonesInfo BonesInfo, ref CascadablePickOptionDataSetAsync<SaveBonesInfo> Options)
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(BonesInfo), BonesInfo.GetNullString()),
                    Debug.Arg(nameof(Options), Options.GetNullString()),
                });

            Debug.Log($"Add Debug Internals ({9999})", Indent: indent[2]);
            Options.Add(new CascadablePickOptionDataAsync<SaveBonesInfo>
            {
                Text = $"View Debug Internals".Color("K"),
                Priority = 9999,
                Icon = SaveBonesInfo.DebugInternalsIcon,
                Hotkey = 'x',
                Callback = SaveBonesInfo.ShowDebugInternalsAsync,
            });
        }

        public void SetParentTransform(Component Component, Transform Transform = null)
        {
            Transform ??= transform;
            Component.gameObject.SetActive(value: false);
            Component.transform.SetParent(Transform, worldPositionStays: false);
        }

        public void SetupContext()
        {
            MainNavContext.buttonHandlers = new Dictionary<InputButtonTypes, Action>();
            MainNavContext.buttonHandlers.Set(InputButtonTypes.CancelButton, Event.Helpers.Handle(Exit));

            MidHorizNav.SetAxis(InputAxisTypes.NavigationXAxis);
            MidHorizNav.contexts.Clear();
            MidHorizNav.contexts.Add(BackButton.navigationContext);
            MidHorizNav.contexts.Add(BonesScroller.GetNavigationContext());
            MidHorizNav.Setup();
            MidHorizNav.parentContext = MainNavContext;

            LegendBar.GetNavigationContext().parentContext = MidHorizNav;
        }

        private bool IsBonesToShow(SaveBonesInfo SaveBonesInfo)
        {
            try
            {
                bool isBlocked = SaveBonesInfo.IsBlocked;
                if (VisibilityMode == VisibilityModes.Allowed
                    && isBlocked)
                    return false;

                if (VisibilityMode == VisibilityModes.Blocked
                    && !isBlocked)
                    return false;

                if (SaveBonesInfo.BonesSources.Select(bs => bs.Type) is not IEnumerable<IBonesSource.SourceType> sourceTypes)
                    return false;

                if (SourceMode == SourceModes.File
                    && !sourceTypes.Any(st => st.IsOnDisk()))
                    return false;

                if (SourceMode == SourceModes.Mod
                    && !sourceTypes.Any(st => st.IsModded()))
                    return false;

                if (SourceMode == SourceModes.Online
                    && !sourceTypes.Any(st => st.IsOnline()))
                    return false;

                if (!BonesManager.IsVersionCompatible(SaveBonesInfo))
                    return false;

                return true;
            }
            catch (Exception x)
            {
                Utils.Error($"Failed determining whether {nameof(SaveBonesInfo)} {{{SaveBonesInfo?.ID ?? "MISSING_BONES_INFO"}}} should be shown for {nameof(SourceMode)} {SourceMode} and {nameof(VisibilityMode)} {VisibilityMode}", x);
                return false;
            }
        }

        public override void Show()
        {
            //Utils.Log($"{nameof(BonesManagement)}.{nameof(Show)}");

            using (var status = new Loading.Status($"Loading Bones...", "Loading Bones"))
            {
                if (SaveBonesInfoCache is not IEnumerable<SaveBonesInfo> cachedBonesInfos
                    || SaveBonesInfosToUIElements(cachedBonesInfos) is not List<BonesInfoData> bareBones
                    || bareBones.IsNullOrEmpty()
                    || (Bones = new(bareBones)).IsNullOrEmpty())
                {
                    Utils.Error($"{nameof(BonesManagement)}.{nameof(Show)}: failed to get choices");
                    CompletionSource?.TrySetResult(null);
                    Exit();
                    return;
                }
            

                base.Show();

                MainNavContext.commandHandlers ??= new();
                MainNavContext.commandHandlers.Set(CMD_INSERT, Event.Helpers.Handle(HandleDeleteAll));
                MainNavContext.commandHandlers.Set(CMD_OPTION, Event.Helpers.Handle(HandleModesButton));
                //MainNavContext.commandHandlers.Set(CMD_HELP, Event.Helpers.Handle(HandleDownloadButton));
                //MainNavContext.commandHandlers.Set(???, Event.Helpers.Handle(HandleUploadButton));

                BackButton.gameObject.SetActive(value: true);
                if (BackButton.navigationContext == null)
                    BackButton.Awake();
                BackButton.navigationContext.buttonHandlers = new Dictionary<InputButtonTypes, Action>();
                BackButton.navigationContext.buttonHandlers.Set(InputButtonTypes.AcceptButton, Event.Helpers.Handle(Exit));

                BonesScroller.gameObject.SetActive(value: true);
                BonesScroller.scrollContext.wraps = true;
                BonesScroller.BeforeShow(Bones);

                for (int i = 0; i < (BonesScroller.selectionClones?.Count ?? 0); i++)
                {
                    if (BonesScroller.TryGetSelectionElementsAtIndex(i, Bones, out _, out BonesInfoData bonesData, out SaveManagementRow saveRow))
                    {
                        saveRow.setBonesData(bonesData);
                        saveRow.deleteButton.context.buttonHandlers = BonesManagementRow.DeleteButtonHandler;
                        saveRow.context.context.commandHandlers = BonesManagementRow.CommandHandlers;
                    }
                }
                SelectionChoiceLocationBox.RemoveAll(delegate (KeyValuePair<SaveManagementRow, GameObject> entry)
                {
                    return !BonesScroller.selectionClones.Any(delegate (FrameworkUnityScrollChild element)
                    {
                        return entry.Key == element.gameObject.GetComponent<SaveManagementRow>();
                    });
                });
            }

            if (Preselected != null
                || MainMenuBones.ReturnToBones != null)
            {
                Preselected ??= MainMenuBones.ReturnToBones;
                bool isBones(FrameworkDataElement element)
                    => element is BonesInfoData bonesData
                    && bonesData.BonesInfo.ID == Preselected.ID
                    ;
                BonesScroller.scrollContext.selectedPosition = Math.Clamp(Bones.FindIndex(isBones), 0, Bones.Count - 1);
            }
            else
            if (SelectFirst)
            {
                SelectFirst = false;
                BonesScroller.scrollContext.selectedPosition = 0;
            }
            else
            if (BonesScroller.scrollContext.selectedPosition >= Bones.Count)
                BonesScroller.scrollContext.selectedPosition = Math.Max(Bones.Count - 1, 0);

            BonesScroller.onSelected.RemoveAllListeners();
            BonesScroller.onSelected.AddListener(SelectedBones);

            BonesScroller.onHighlight.RemoveAllListeners();
            BonesScroller.onHighlight.AddListener(HighlightedBones);

            SetupContext();
            EnableNavContext();
            UpdateLegendBar();
            UpdateMenuBars();

            if (Options.EnableOsseousAshDownloads)
                Loading.SetLoadingStatus(null);
        }

        public override void Hide()
        {
            base.Hide();
            _SaveBonesInfoCache?.Clear();
            _SaveBonesInfoCache = null;
            DisableNavContext();
            gameObject.SetActive(value: false);
            Printed = false;
        }

        public void EnableNavContext()
        {
            MainNavContext.disabled = false;
            BonesScroller.GetNavigationContext().ActivateAndEnable();
        }

        public bool IsInsideActiveContext(NavigationContext NavigationContext)
        {
            if (NavigationContext is null)
                return false;

            if (NavigationController.instance is not NavigationController navController)
                return false;

            if (navController.activeContext is not NavigationContext activeContext)
                return false;

            return activeContext.IsInside(NavigationContext);
        }

        public void DisableNavContext(bool deactivate)
        {
            if (deactivate
                && IsInsideActiveContext(MainNavContext))
                NavigationController.instance.activeContext = null;
            MainNavContext.disabled = true;
        }

        public void DisableNavContext()
            => DisableNavContext(true)
            ;

        public async void SelectedBones(FrameworkDataElement data)
        {
            if (data is BonesInfoData bonesData)
            {
                var result = await AskHowManageBones(bonesData.BonesInfo);

                if (!result.IsSilent())
                {
                    //Utils.Log($"SelectedBones.result: {result} (Exit)");
                    CompletionSource?.TrySetResult(null);
                    Exit();
                }
                else
                {
                    //Utils.Log($"SelectedBones.result: {result} (Show)");
                    Show();
                }
            }
            // CompletionSource?.TrySetResult(bonesData.BonesInfo);
        }

        private async Task<UIUtils.CascadableResult> AskHowManageBones(SaveBonesInfo BonesInfo)
        {
            if (BonesInfo.IsDummy)
                return UIUtils.CascadableResult.CancelSilent;

            var options = new CascadablePickOptionDataSetAsync<SaveBonesInfo>(BonesInfo, UIUtils.CascadableResult.BackSilent, UIUtils.CascadableResult.CancelSilent);
            var tB = TextBuilder.Get(); //WEvent.NewStringBuilder();
            var result = UIUtils.CascadableResult.Continue;
            int defaultSelection = 0;
            string title = $"Manage {Grammar.MakePossessive(BonesInfo.GetName())} Bones".Colored("yellow");
            try
            {
                do
                {
                    tB.Clear();
                    options.ClearItems(Dispose: true);

                    BonesInfo.GetBonesMenuDataRowStrings(IncludeVersionWarning: true)
                        .Aggregate(
                            seed: tB,
                            func: (a, n) => a.Append(n).AppendLine())
                        ;

                    tB.AppendLine().Append("Use the options below to manage these bones:")
                        .AppendLineEnd();

                    
                    InvokeManageBonesPickOptionsDelegates(BonesInfo, ref options);

                    if (options.IsNullOrEmpty())
                    {
                        tB.Clear()
                            .Append("No options available to manage these bones.")
                            .AppendLine()
                            .AppendLine().Append("This is very likely to be a bug.")
                            .AppendLine()
                            .AppendLine().Append("Please contact ").Append(Utils.AuthorOnPlatforms).Append(" with a copy of your player log.")
                            .AppendLine().Append("If you have a copy of these bones on disk, please send it along with your player log if you do decide to get in contact");

                        await Popup.NewPopupMessageAsync(
                            message: tB.ToString(),
                            buttons: UIUtils.BummerButton,
                            title: title,
                            afterRender: BonesInfo.FlippedRender);

                        return UIUtils.CascadableResult.CancelSilent;
                    }

                    result = await UIUtils.PerformPickOptionAsync(
                        OptionDataSet: options,
                        Title: title,
                        Intro: tB.ToString(),
                        IntroIcon: BonesInfo.FlippedRender,
                        DefaultSelected: defaultSelection,
                        LastSelectedCallback: c => defaultSelection = Math.Clamp(c, 0, options.Count - 1));

                    //Utils.Log($"AskHowManageBones.result: {result}");
                }
                while (result.IsContinue());

            }
            catch (Exception x)
            {
                Utils.Error($"Failed to ask player how they'd like to manage their bones", x);
                return UIUtils.CascadableResult.Cancel;
            }
            finally
            {
                options?.Dispose();
            }
            return result;
        }

        public void HighlightedBones(FrameworkDataElement data)
        {
            int selectedPos = BonesScroller.selectedPosition;
            if (data is BonesInfoData bonesData
                && BonesScroller.selectionClones[selectedPos] is FrameworkUnityScrollChild selectionClone
                && selectionClone.gameObject.GetComponent<SaveManagementRow>() is SaveManagementRow saveRow)
            {
                // Utils.Log($"HighlightedBones {selectedPos}");
                // this *was* working, but seemingly doesn't, now...
                BonesScroller.PostSetup.Invoke(selectionClone, selectionClone.scrollContext, bonesData, selectedPos);

                saveRow.setBonesData(bonesData);
                saveRow.deleteButton.context.buttonHandlers = BonesManagementRow.DeleteButtonHandler;
                saveRow.context.context.commandHandlers = BonesManagementRow.CommandHandlers;

                saveRow.Update();

                if (bonesData.BonesInfo is SaveBonesInfo bonesInfo
                    && bonesInfo.IsCrematable)
                {
                    saveRow.deleteButton.context.disabled = !bonesInfo.IsCrematable;
                    saveRow.deleteButton.enabled = bonesInfo.IsCrematable;
                    saveRow.deleteButton.gameObject.SetActive(value: bonesInfo.IsCrematable);
                }
            }
        }

        public void SelectedAllBones(FrameworkDataElement data)
        {
            if (data is MenuOption menuData)
            {
                if (menuData.InputCommand == CMD_INSERT)
                {
                    HandleDeleteAll();
                }
            }
        }

        public void HighlightedAllBones(FrameworkDataElement data)
        {
            /*if (data is MenuOption menuData)
            {
                if (menuData.InputCommand == CMD_INSERT
                    && !menuData.Description.StartsWith("{{red|"))
                    menuData.Description = menuData.Description.Colored("red");
                else
                if (menuData.InputCommand != CMD_INSERT
                    && menuData.Description.StartsWith("{{red|"))
                    menuData.Description = menuData.Description.Strip();
            }*/
        }

        public async Task<SaveBonesInfo> BonesMenu()
        {
            gameObject.SetActive(value: true);

            SelectFirst = Preselected == null
                && MainMenuBones.ReturnToBones == null;

            while (true)
            {
                CompletionSource?.TrySetCanceled();
                CompletionSource = new TaskCompletionSource<SaveBonesInfo>();

                await The.UiContext;
                ControlManager.ResetInput();

                Show();

                var bonesInfo = await CompletionSource.Task;
                DisableNavContext();

                await The.UiContext;

                if (bonesInfo == null)
                    break;

                try
                {
                    if (bonesInfo.JSON is not SaveBonesJSON json)
                    {
                        await Popup.ShowAsync("That bones file appears to be missing an info file, or the info file has been lost during load." +
                            $"\n\nPlease contact {Utils.AuthorOnPlatforms} to see if the file can be recovered.");
                    }
                    else
                    if (json.SaveVersion < Const.MIN_SAVE_VERSION)
                    {
                        await Popup.ShowAsync("That bones file has an impossibly low save version and has either been modified haphazardly or did something goofy while saving." +
                            $"\n\nPlease contact {Utils.AuthorOnPlatforms} to see if the file can be recovered.");
                    }
                    else
                    if (await bonesInfo.TryRestoreModsAsync())
                    {
                        Hide();
                        return bonesInfo;
                    }
                }
                catch (Exception x)
                {
                    Utils.Error("Bones Menu", x);
                }
            }
            Hide();
            return null;
        }

        public void Exit()
        {
            _SaveBonesInfoCache?.Clear();
            _SaveBonesInfoCache = null;
            Printed = false;
            MetricsManager.LogEditorInfo("Exiting bones screen");
            CompletionSource?.TrySetResult(null);
            ControlManager.ResetInput();
        }

        private async Task<IEnumerable<SaveBonesInfo>> BonesDeletionContext()
            => await BonesManager.CremateAllLunarRegentsAsync(
                Where: IsBonesToShow, 
                BeforeDeletionLoop: () => DisableNavContext(false),
                AfterDeletionLoop: EnableNavContext)
            ;

        public async void HandleDeleteAll()
        {
            if ((await NavigationController.instance.SuspendContextWhile(BonesDeletionContext)) is not IEnumerable<SaveBonesInfo> currentBonesInfos
                || currentBonesInfos.IsNullOrEmpty()
                || SaveBonesInfosToUIElements(currentBonesInfos) is not IEnumerable<BonesInfoData> bareBones
                || !bareBones.IsNullOrEmpty()
                || (Bones = new(bareBones)).IsNullOrEmpty())
            {
                Exit();
                return;
            }
            Show();
        }

        public static Task HandleDeleteAllTask()
            => Task.Run(() =>
            {
                if (CheckInit())
                    instance?.HandleDeleteAll();
            });

        /*public void HandleDownloadButton()
        {
            if (!IsInsideActiveContext(BonesScroller.GetNavigationContext()))
                return;

            if (Bones[BonesScroller.selectedPosition] is not BonesInfoData bonesData
                || bonesData.BonesInfo is not SaveBonesInfo bonesInfo
                || bonesInfo.BonesSources.All(bs => !bs.IsOnline()))
                return;

            try
            {
                ServerUtils.ManageBonesDownloadAsync(bonesInfo).WaitResult();
                Show();
            }
            catch (Exception x)
            {
                Utils.Error(nameof(HandleDownloadButton), x);
            }
        }*/

        /*public void HandleUploadButton()
        {
            if (!IsInsideActiveContext(BonesScroller.GetNavigationContext()))
                return;

            if (Bones[BonesScroller.selectedPosition] is not BonesInfoData bonesData
                || bonesData.BonesInfo is not SaveBonesInfo bonesInfo
                || bonesInfo.FileLocationData.Type != FileLocationData.LocationType.Online)
                return;

            try
            {
                UploadBonesAsync(bonesInfo).WaitResult();
                Show();
            }
            catch (Exception x)
            {
                Utils.Error(nameof(HandleUploadButton), x);
            }
        }*/

        public void HandleModsButton()
        {
            if (!IsInsideActiveContext(BonesScroller.GetNavigationContext()))
                return;

            if (Bones[BonesScroller.selectedPosition] is not BonesInfoData bonesData
                || bonesData.BonesInfo is not SaveBonesInfo bonesInfo)
                return;

            CompletionSource?.TrySetResult(bonesInfo);
        }

        public void HandleModesButton()
        {
            VisibilityMode = (VisibilityModes)(((int)VisibilityMode + 1) % Enum.GetValues(typeof(VisibilityModes)).Length);
            _SaveBonesInfoCache?.Clear();
            _SaveBonesInfoCache = null;
            Show();
        }

        public static async Task PerformDelete(
            SaveBonesInfo BonesInfo,
            Action BeforeDeletion,
            Action<UIUtils.CascadableResult> AfterDeletion
            )
        {
            using var indent = new Indent();
            Debug.LogTypeMethod(
                Indent: indent[1],
                ArgPairs: new Debug.ArgPair[]
                {
                    Debug.Arg(nameof(BonesInfo), BonesInfo.GetNullString()),
                    Debug.Arg(nameof(BeforeDeletion), BeforeDeletion.GetNullString()),
                    Debug.Arg(nameof(AfterDeletion), AfterDeletion.GetNullString()),
                });

            List<QudMenuItem> buttons = PopupMessage.AcceptCancelButtonWithoutHotkey;
            if (CapabilityManager.CurrentPlatformClassification() != CapabilityManager.PlatformClassification.PC)
                buttons = PopupMessage.AcceptCancelButton;

            string title = $"Cremate {BonesInfo.GetName()}".Colored("R");
            if ((await Popup.NewPopupMessageAsync(
                    message: $"Are you sure you want to cremate {BonesInfo.GetName()}'s bones?",
                    buttons: buttons,
                    title: title,
                    DefaultSelected: 1)
                ).command != "Cancel")
            {
                Debug.Log(nameof(BeforeDeletion), Indent: indent[2]);
                BeforeDeletion?.Invoke();

                Debug.Log(nameof(BonesInfo.CremateAsync), Indent: indent[2]);
                var result = await BonesInfo.CremateAsync();

                if (result.IsCancel())
                    return;

                Debug.Log(nameof(AfterDeletion), Indent: indent[2]);
                AfterDeletion?.Invoke(result);

                if (!result.IsContinue()
                    && !result.IsSilent())
                {
                    await Popup.NewPopupMessageAsync($"Cremation of {BonesInfo.GetName()}'s bones cancelled!", PopupMessage.AcceptButton);
                    return;
                }

                string message = result.IsContinue()
                    ? "Bones Cremated!"
                    : "Failed cremating bones!"
                    ;

                Debug.Log(nameof(Popup.NewPopupMessageAsync), Indent: indent[2]);
                await Popup.NewPopupMessageAsync(message, PopupMessage.AcceptButton);

                Debug.CheckYeh(Debug.CallingTypeAndMethodNames(), Indent: indent[1]);
            }
        }

        public static async Task<UIUtils.CascadableResult> PerformDelete(SaveBonesInfo BonesInfo)
        {
            if (instance == null)
            {
                Utils.Warn($"Somehow tried to call static {nameof(BonesManagement)}.{nameof(PerformDelete)} with null {nameof(instance)}");
                return UIUtils.CascadableResult.CancelSilent;
            }

            var bones = instance.Bones;
            var bonesScroller = instance.BonesScroller;

            int selectedPos = instance.Bones.IndexOf(bonesScroller.choices.FirstOrDefault(data => data.Id == BonesInfo.ID));

            bool hadOnline = BonesInfo.BonesSources.AnyOnline();

            await PerformDelete(BonesInfo, null, null);

            if (selectedPos >= 0
                && hadOnline)
                if (bonesScroller.TryGetSelectionElementsAtIndex(selectedPos, bones, out _, out BonesInfoData bonesData, out SaveManagementRow saveRow))
                    saveRow.SetBonesDeleteButton(bonesData, PerformSetButtonActive: true);

            if (BonesInfo.BonesSources.IsNullOrEmpty())
            {
                instance.SaveBonesInfoCache?.Remove(BonesInfo);
                return UIUtils.CascadableResult.CancelSilent;
            }

            return UIUtils.CascadableResult.Continue;
        }

        public async void HandleDelete()
        {
            if (!IsInsideActiveContext(BonesScroller.GetNavigationContext()))
                return;

            int selectedPos = BonesScroller.selectedPosition;

            if (Bones[selectedPos] is not BonesInfoData bonesData
                || bonesData.BonesInfo is not SaveBonesInfo bonesInfo
                || !bonesInfo.IsCrematable)
                return;

            bool hasOnline = bonesInfo.BonesSources.Any(bs => bs.IsOnline());

            await PerformDelete(
                BonesInfo: bonesInfo,
                BeforeDeletion: () => DisableNavContext(),
                AfterDeletion: delegate (UIUtils.CascadableResult success)
                {
                    if (success.IsContinue())
                    {
                        if (!bonesInfo.BonesSources.IsNullOrEmpty())
                        {
                            if (BonesScroller.selectionClones[selectedPos] is FrameworkUnityScrollChild selectionClone
                                && selectionClone.gameObject.GetComponent<SaveManagementRow>() is SaveManagementRow saveRow)
                            {
                                //Utils.Log($"HandleDelete");
                                BonesScroller.PostSetup.Invoke(selectionClone, selectionClone.scrollContext, bonesData, BonesScroller.selectedPosition);
                                saveRow.setBonesData(bonesData);
                                saveRow.Update();
                            }
                        }
                        else
                            SaveBonesInfoCache?.Remove(bonesInfo);
                    }
                    EnableNavContext();
                });

            if (hasOnline)
                if (BonesScroller.TryGetSelectionElementsAtIndex(selectedPos, Bones, out _, out bonesData, out SaveManagementRow saveRow))
                    saveRow.SetBonesDeleteButton(bonesData, PerformSetButtonActive: true);
            
            if (SaveBonesInfoCache is not IEnumerable<SaveBonesInfo> cachedBonesInfos
                || SaveBonesInfosToUIElements(cachedBonesInfos) is not IEnumerable<BonesInfoData> bareBones
                || bareBones.IsNullOrEmpty()
                || (Bones = new(bareBones)).IsNullOrEmpty())
                Exit();
            else
                Show();
        }

        public MenuOption GetVisibilityMenuOptions()
            => new MenuOption
            {
                InputCommand = CMD_OPTION,
                Description = $"{VisibilityModes.Allowed.ColorIfMatches(VisibilityMode, "y", "K")}/" +
                    $"{VisibilityModes.Blocked.ColorIfMatches(VisibilityMode, "y", "K")}/" +
                    $"{VisibilityModes.All.ColorIfMatches(VisibilityMode, "y", "K")}",
            }
            ;

        public IEnumerable<MenuOption> GetLegendBarOptions()
        {
            yield return new MenuOption
            {
                InputCommand = "NavigationXYAxis",
                Description = "Navigate",
            };
            yield return new MenuOption
            {
                InputCommand = CMD_ACCEPT,
                Description = "Select",
            };
            /*yield return new MenuOption
            {
                InputCommand = CMD_HELP,
                Description = "Download"
            };*/

            yield return GetVisibilityMenuOptions();

            yield return new MenuOption
            {
                InputCommand = CMD_DELETE,
                Description = "Cremate",
            };
            yield return new MenuOption
            {
                InputCommand = CMD_INSERT,
                Description = "Cremate All",
            };
        }

        public void UpdateLegendBar()
        {
            if (!LegendBar.gameObject.activeSelf)
                LegendBar.gameObject.SetActive(value: true);

            LegendBar.GetNavigationContext().disabled = true;
            LegendBar.BeforeShow(GetLegendBarOptions());

            if (MoveLegendBar
                && BonesScroller.transform.parent is RectTransform bonesScrollerParentRectTransform)
            {
                MoveLegendBar = false;

                if (LegendBar.GetComponent<RectTransform>() is RectTransform legendRectTransform)
                {
                    float childWidth = 0;
                    foreach (var childRect in legendRectTransform.GetComponentsInChildren<RectTransform>())
                    {
                        if (childRect.gameObject.name.StartsWith("KeyMenuOption"))
                        {
                            Utils.Log($"Adding {childRect.rect.width} to {nameof(LegendBar)} {nameof(childWidth)}");
                            childWidth += childRect.rect.width;
                        }
                    }
                }
            }
        }

        public void UpdateMenuBars()
        {
            if (!AllBonesMenuBar.gameObject.activeSelf)
                AllBonesMenuBar.gameObject.SetActive(value: true);

            AllBonesMenuBar.GetNavigationContext().disabled = false;
            AllBonesMenuBar.BeforeShow(MenuBarOptions);

            if (MoveAllBonesMenuBar
                && BonesScroller.transform.parent is RectTransform bonesScrollerParentRectTransform)
            {
                MoveAllBonesMenuBar = false;
                /*float bonesScrollerYWithMulti = bonesScrollerParentRectTransform.rect.y * GetConfigBonesYMulti();
                float bonesScrollerXWithMulti = bonesScrollerParentRectTransform.rect.x * GetConfigBonesXMulti();*/

                if (AllBonesMenuBar.GetComponent<RectTransform>() is RectTransform allBonesRectTransform)
                {
                    /*if (TryGetConfigParamTyped("MenuColor", s => s?.EqualsNoCase("Yes") is true, out bool menuColor))
                    {
                        foreach (var childImage in allBonesRectTransform.GetComponentsInChildren<Image>())
                        {
                            if (childImage.gameObject.name.StartsWith("KeyMenuOption"))
                            {
                                if (menuColor)
                                    childImage.color = The.Color.Green.WithAlpha(0.75f);
                                else
                                    childImage.color = The.Color.Green.WithAlpha(0);
                            }
                        }
                    }*/

                    float childWidth = 0;
                    foreach (var childRect in allBonesRectTransform.GetComponentsInChildren<RectTransform>())
                    {
                        if (childRect.gameObject.name.StartsWith("KeyMenuOption"))
                        {
                            Utils.Log($"Adding {childRect.rect.width} to {nameof(AllBonesMenuBar)} {nameof(childWidth)}");
                            childWidth += childRect.rect.width;
                        }
                    }
                }
            }
        }

        public void Update()
        {
            if (MainNavContext.IsActive()
                && IsInsideActiveContext(BonesScroller.GetNavigationContext()) != WasInScroller)
            {
                UpdateLegendBar();
            }
        }

        public void ControllerChanged()
        {
            UpdateLegendBar();
        }

        public static IEnumerable<BonesInfoData> SaveBonesInfosToUIElements(IEnumerable<SaveBonesInfo> SaveGameInfoList)
            => !SaveGameInfoList.IsNullOrEmpty()
            ? SaveGameInfoList.Aggregate(
                seed: new List<BonesInfoData>(),
                func: delegate (List<BonesInfoData> accumulator, SaveBonesInfo next)
                {
                    accumulator.Add(
                        item: new BonesInfoData
                        { 
                            BonesInfo = next,
                        });
                    return accumulator;
                })
            : new()
            ;

/*
        public static bool TryGetConfigParamTyped<T>(string Key, Func<string, T> Parse, out T Result)
        {
            Result = default;
            if (BonesManager.GetSaveBonesMenuBarConfigAsync() is Task<Dictionary<string, string>> paramPairsTask)
            {
                Utils.Log($"{Utils.CallChain(nameof(TryGetConfigParamTyped), nameof(paramPairsTask))}({nameof(Key)}: {Key})");
                paramPairsTask.Wait();
                if (paramPairsTask.Result is Dictionary<string, string> paramPairs
                    && paramPairs.TryGetValue(Key, out string valueRaw))
                {
                    try
                    {
                        Result = Parse(valueRaw);
                        return true;
                    }
                    catch (Exception x)
                    {
                        string parseNull = Parse != null
                            ? " not"
                            : null
                            ;
                        Utils.Error($"Failed to parse {nameof(valueRaw)} of type {typeof(T).Name} using passed {nameof(Parse)} (which was{parseNull} null)", x);
                        Result = default;
                        return false;
                    }
                }
            }
            return false;
        }

        public float GetConfigBonesYMulti()
        {
            if (TryGetConfigParamTyped("BonesYMulti", float.Parse, out float result))
                return result;

            return 2f;
        }

        public float GetConfigBonesXMulti()
        {
            if (TryGetConfigParamTyped("BonesXMulti", float.Parse, out float result))
                return result;

            return 0f;
        }

        public float GetConfigMenuYMulti()
        {
            if (TryGetConfigParamTyped("MenuYMulti", float.Parse, out float result))
                return result;

            return -3.5f;
        }

        public float GetConfigMenuXMulti()
        {
            if (TryGetConfigParamTyped("MenuXMulti", float.Parse, out float result))
                return result;

            return 0f;
        }

        public float GetConfigLegendYMulti()
        {
            if (TryGetConfigParamTyped("LegendYMulti", float.Parse, out float result))
                return result;

            return -2.5f;
        }

        public float GetConfigLegendXMulti()
        {
            if (TryGetConfigParamTyped("LegendXMulti", float.Parse, out float result))
                return result;

            return 0f;
        }*/
    }
}
