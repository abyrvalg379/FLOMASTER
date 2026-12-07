using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace FLOMASTER.Services
{
    /// <summary>
    /// Jumplist таскбара (ICustomDestinationList, Windows 7+): на ярлыке FLOMASTER — категории
    /// Projects (пины + recent) и Profiles, запуск через CLI (--open / --launch — трей-инстанс
    /// не трогается, CLI-инстанс открывает файл и выходит). Списки кешируются ОС; обновляются
    /// при старте и при смене корней/профилей. Jumplist — косметика ОС: любая ошибка тихо
    /// гасится в лог, на работу лаунчера не влияет.
    /// </summary>
    public static class JumpListService
    {
        private const int MaxItems = 8;

        /// <summary>Сборка пунктов (чистая — юнит-тестируемая): «заголовок|аргументы».</summary>
        public static List<(string Title, string Arguments)> BuildItems(
            IEnumerable<(string Title, string Path)> pinned,
            IEnumerable<(string Title, string Path)> recent,
            IEnumerable<string> profileNames)
        {
            var items = new List<(string, string)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (title, path) in pinned.Concat(recent))
            {
                if (items.Count >= MaxItems) break;
                if (string.IsNullOrEmpty(path) || !seen.Add(path)) continue;
                items.Add((title, $"--open \"{path}\""));
            }
            foreach (var name in profileNames)
            {
                if (items.Count >= MaxItems) break;
                if (string.IsNullOrWhiteSpace(name)) continue;
                items.Add((name, $"--launch \"{name}\""));
            }
            return items;
        }

        /// <summary>Обновить jumplist (категории Projects + Profiles). Никогда не бросает.</summary>
        public static void Update(string exePath, List<(string Title, string Arguments)> projects,
            List<(string Title, string Arguments)> profiles)
        {
            try
            {
                if (string.IsNullOrEmpty(exePath)) return;
                var cdl = (ICustomDestinationList)Activator.CreateInstance(
                    Type.GetTypeFromCLSID(new Guid("77f10bc0-10c4-11df-b9d3-005056c00008"))!);
                try
                {
                    cdl.SetAppID("FLOMASTER.Launcher");
                    var iid = _iobjectArrayIid;
                    cdl.BeginList(out _, ref iid, out _);
                    if (projects.Count > 0)
                        cdl.AppendCategory("Projects", MakeCollection(exePath, projects));
                    if (profiles.Count > 0)
                        cdl.AppendCategory("Profiles", MakeCollection(exePath, profiles));
                    cdl.CommitList();
                }
                finally
                {
                    Marshal.ReleaseComObject(cdl);
                }
                Logger.Log("JumpList", $"updated: {projects.Count} projects, {profiles.Count} profiles", "info");
            }
            catch (Exception ex)
            {
                Logger.Log("JumpList", $"update failed: {ex.Message}", "warn");
            }
        }

        private static readonly Guid _iobjectArrayIid = new("92ca9dcd-5622-4bba-a805-5e9f541bd8c9");

        private static IObjectArray MakeCollection(string exePath, List<(string Title, string Arguments)> items)
        {
            var collection = (IObjectCollection)Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("2d3468c1-36a7-43b6-ac24-d3f02fd9607a"))!); // CEnumerableObjectCollection
            foreach (var (title, arguments) in items)
            {
                var link = (IShellLinkW)Activator.CreateInstance(
                    Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"))!);
                link.SetPath(exePath);
                link.SetArguments(arguments);
                link.SetDescription(title);
                collection.AddObject(link);
            }
            return collection;
        }

        [ComImport, Guid("92ca9dcd-5622-4bba-a805-5e9f541bd8c9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IObjectArray
        {
            void GetCount(out uint cObjects);
            void GetAt(uint iIndex, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        }

        [ComImport, Guid("5632b1a4-e38a-400a-928a-d4cd630f1203"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IObjectCollection : IObjectArray
        {
            new void GetCount(out uint cObjects);
            new void GetAt(uint iIndex, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
            void AddObject([MarshalAs(UnmanagedType.IUnknown)] object pv);
            void AddFromArray(IObjectArray poa);
            void RemoveObjectAt(uint iIndex);
            void Clear();
        }

        [ComImport, Guid("6332debf-87b5-4670-90c0-5e57b408a49e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ICustomDestinationList
        {
            void SetAppID([MarshalAs(UnmanagedType.LPWStr)] string pszAppID);
            void BeginList(out uint pcMaxSlots, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
            void AppendCategory([MarshalAs(UnmanagedType.LPWStr)] string pszCategory, IObjectArray poa);
            void AppendKnownCategory(int category);
            void AddUserTasks(IObjectArray poa);
            void CommitList();
            void GetRemovedDestinations(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
            void DeleteList([MarshalAs(UnmanagedType.LPWStr)] string pszAppID);
            void AbortList();
        }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszName, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string psz);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszDir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string psz);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszArgs, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string psz);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short w);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int i);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszIconPath, int cch, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string psz, int i);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string psz, uint dw);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string psz);
        }
    }
}
