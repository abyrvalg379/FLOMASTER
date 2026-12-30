using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FLOMASTER.Models;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;

namespace FLOMASTER
{
    public partial class OverlayWindow
    {
        /// <summary>Плитка: полезная нагрузка (Preset/Profile/строка-файл) + данные отображения.</summary>
        public class OverlayTile : INotifyPropertyChanged
        {
            private Visibility _tileVisibility = Visibility.Visible;

            public event PropertyChangedEventHandler? PropertyChanged;

            public string Title { get; set; } = "";
            private string _subtitle = "";
            public string Subtitle
            {
                get => _subtitle;
                set
                {
                    if (_subtitle == value) return;
                    _subtitle = value;
                    PropertyChanged?.Invoke(this, new(nameof(Subtitle)));
                }
            }

            /// <summary>Тултип плитки (null = без тултипа): подсказки по семейству DCC, см. MainViewModel.GetHintForApp.</summary>
            public string? Hint { get; set; }
            public ImageSource? Icon { get; set; }
            public string Monogram { get; set; } = "";
            public string Badge { get; set; } = "";
            public string Dir { get; set; } = "";
            public object? Payload { get; set; }

            /// <summary>Полный путь файла — тултип строк Recent/Projects (путь из строки убран).</summary>
            public string FullPath { get; set; } = "";

            /// <summary>Время открытия для строки Recent («HH:mm» сегодня / «dd.MM.yy» старше).</summary>
            public string TimeLabel { get; set; } = "";

            /// <summary>Закреплён ли файл (строки Projects): булавка подсвечена акцентом.</summary>
            public bool IsPinned { get; set; }

            /// <summary>Мета строки Projects («12.4 MB · 03.12»); пусто — файла нет или мета выключена.</summary>
            public string Meta { get; set; } = "";

            /// <summary>Имя файла без хвоста версии (Run до _vNNN); при выкл подсветки — имя целиком.</summary>
            public string NameHead { get; set; } = "";

            /// <summary>Хвост _vNNN акцентом (Run); пусто — версии нет или подсветка выключена.</summary>
            public string NameVersion { get; set; } = "";

            /// <summary>Расширение файла (Run после хвоста версии).</summary>
            public string NameExt { get; set; } = "";

            /// <summary>Чип-группа запущенных инстансов («NukeX ×3»): клик раскрывает.</summary>
            public bool IsGroupHeader { get; set; }

            /// <summary>Чип «свернуть группу» при раскрытом состоянии.</summary>
            public bool IsCollapseChip { get; set; }

            /// <summary>Ключ группы версий (_vNNN-семейство); null — одиночный файл.</summary>
            public string? GroupKey { get; set; }

            /// <summary>Счётчик скрытых версий («(+11)»); пусто — не группа.</summary>
            public string GroupLabel { get; set; } = "";

            /// <summary>Строка-группа: основная (последняя/запиненная) версия.</summary>
            public bool IsGroupMain { get; set; }

            /// <summary>Строка-версия внутри раскрытой группы (лёгкий отступ).</summary>
            public bool IsGroupMember { get; set; }

            /// <summary>Группа раскрыта (chevron вниз). INPC — тоггл меняет иконку без ребилда.</summary>
            public bool IsGroupExpanded
            {
                get => _groupExpanded;
                set
                {
                    _groupExpanded = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsGroupExpanded)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GroupChevron)));
                }
            }
            private bool _groupExpanded;

            /// <summary>Глиф chevron группы: свёрнута — вниз (E70D), раскрыта — вверх (E70E).</summary>
            public string GroupChevron => IsGroupExpanded ? "" : "";

            /// <summary>Цветная точка проекта (по корню) — детерминированный hue из UiHelper.RootBrush.</summary>
            public Brush? ProjectDot { get; set; }

            /// <summary>Видимость плитки при поиске (INPC — без пересборки контейнеров, без дрожи).</summary>
            public Visibility TileVisibility
            {
                get => _tileVisibility;
                set { if (_tileVisibility == value) return; _tileVisibility = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TileVisibility))); }
            }
        }

        /// <summary>Чип выбора (конфиг/корень проектов).</summary>
        public class OverlayChip
        {
            public string Name { get; set; } = "";
            public string Path { get; set; } = "";
            public bool IsSelected { get; set; }

            /// <summary>На корне назначен OCIO-оверрайд — акцентная точка на чипе.</summary>
            public bool HasOcioOverride { get; set; }

            /// <summary>Тултип чипа (null = без тултипа). Заполняет построитель чипов.</summary>
            public string? Hint { get; set; }
        }
    }
}
