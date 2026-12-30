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
        // ---- Перетаскивание чипов корней: ghost едет за курсором, чипы плавно расступаются
        //      (AnimatedWrapPanel), порядок персистится в конфиг и едет в синк ----

        private OverlayChip? _rootDragChip;
        private Point _rootDragStart;
        private bool _rootDragging;
        private bool _rootDragMoved;
        private RootChipGhost? _rootGhost;
        private int _rootLastInsert = -1;

        /// <summary>Старт потенциального драга: клик запоминается, решение о драге — по порогу в OnPreviewMouseMove.</summary>
        private void RootChip_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: OverlayChip chip }) return;
            _rootDragChip = chip;
            _rootDragStart = e.GetPosition(null);
        }

        /// <summary>Окно — туннельная точка драга: переживает пересоздание чипов при живой перестановке.</summary>
        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            if (_rootDragChip != null && !_rootDragging && e.LeftButton == MouseButtonState.Pressed)
            {
                var pos = e.GetPosition(null);
                if (Math.Abs(pos.X - _rootDragStart.X) >= SystemParameters.MinimumHorizontalDragDistance
                    || Math.Abs(pos.Y - _rootDragStart.Y) >= SystemParameters.MinimumVerticalDragDistance)
                    BeginRootDrag(e);
            }
            if (_rootDragging && _rootDragChip != null)
                UpdateRootDrag(e);
            if (_tileDragTile != null && !_tileDragging && e.LeftButton == MouseButtonState.Pressed)
            {
                var pos = e.GetPosition(null);
                if (Math.Abs(pos.X - _tileDragStart.X) >= SystemParameters.MinimumHorizontalDragDistance
                    || Math.Abs(pos.Y - _tileDragStart.Y) >= SystemParameters.MinimumVerticalDragDistance)
                    BeginTileDrag(e);
            }
            if (_tileDragging && _tileDragTile != null)
                UpdateTileDrag(e);
            base.OnPreviewMouseMove(e);
        }

        private void BeginRootDrag(MouseEventArgs e)
        {
            _rootDragging = true;
            _rootDragMoved = true;
            _rootLastInsert = -1;
            Mouse.Capture(this); // Up вне окна тоже дойдёт
            var chipBtn = RootChipButton(_rootDragChip!.Path);
            if (chipBtn != null)
            {
                // полупрозрачная копия чипа едет за курсором — «взял карточку»
                var layer = AdornerLayer.GetAdornerLayer(RootsList);
                if (layer != null)
                {
                    _rootGhost = new RootChipGhost(RootsList, chipBtn);
                    layer.Add(_rootGhost);
                }
                chipBtn.Opacity = 0.3; // место, откуда взяли, притухает
            }
            UpdateRootDrag(e);
        }

        private void UpdateRootDrag(MouseEventArgs e)
        {
            var pos = e.GetPosition(RootsList);
            if (_rootGhost != null)
            {
                _rootGhost.Position = new Point(pos.X - _rootGhost.Size.Width / 2, pos.Y - _rootGhost.Size.Height / 2);
                _rootGhost.InvalidateVisual();
            }

            var over = RootChipAt(pos);
            if (over == null || over.Path == _rootDragChip!.Path) return;

            // курсор в левой/правой половине чипа-цели задаёт позицию вставки
            var target = RootChipRect(over.Path);
            var to = RootChipIndex(over.Path);
            if (target.HasValue && pos.X > target.Value.X + target.Value.Width / 2) to++;
            var from = RootChipIndex(_rootDragChip.Path);
            if (to > from) to--; // Move-семантика: вставка до смещения
            if (to == from || to == _rootLastInsert) return; // анти-джиттер: не дёргаем лишний раз
            _rootLastInsert = to;
            RootChips.Move(from, to); // AnimatedWrapPanel плавно разведёт чипы
        }

        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (_rootDragging)
            {
                Mouse.Capture(null);
                EndRootDrag();
                // полный новый порядок одним вызовом: конфиг + VM-коллекция (подписка сама перестроит чипы)
                _vm.ReorderProjectRoots(RootChips.Select(c => c.Path));
            }
            if (_tileDragging)
            {
                Mouse.Capture(null);
                EndTileDrag();
                // порядок плиток = порядок пресетов: конфиг + VM-коллекция (подписка пересоберёт плитки)
                _vm.ReorderPresets(AppTiles.Select(t => (Preset)t.Payload!).ToList());
            }
            _rootDragChip = null;
            _tileDragTile = null;
            base.OnPreviewMouseLeftButtonUp(e);
        }

        private void EndRootDrag()
        {
            _rootDragging = false;
            _rootLastInsert = -1;
            if (_rootGhost != null)
            {
                var layer = AdornerLayer.GetAdornerLayer(RootsList);
                layer?.Remove(_rootGhost);
                _rootGhost = null;
            }
            var chipBtn = _rootDragChip != null ? RootChipButton(_rootDragChip.Path) : null;
            if (chipBtn != null) chipBtn.Opacity = 1;
        }

        private int RootChipIndex(string path)
        {
            for (var i = 0; i < RootChips.Count; i++)
                if (RootChips[i].Path == path) return i;
            return -1;
        }

        /// <summary>Чип под точкой (координаты RootsList): hit-тест вверх по визуальному дереву до DataContext-чипа.</summary>
        private OverlayChip? RootChipAt(Point pos)
        {
            if (RootsList.InputHitTest(pos) is not DependencyObject hit) return null;
            while (hit != null)
            {
                if (hit is FrameworkElement { DataContext: OverlayChip chip }) return chip;
                hit = VisualTreeHelper.GetParent(hit);
            }
            return null;
        }

        /// <summary>Кнопка чипа по Path (контейнер ItemsControl → первый Button шаблона).</summary>
        private Button? RootChipButton(string path)
        {
            var item = RootChips.FirstOrDefault(c => c.Path == path);
            if (item == null) return null;
            if (RootsList.ItemContainerGenerator.ContainerFromItem(item) is not DependencyObject container) return null;
            return FindButton(container);
        }

        private static Button? FindButton(DependencyObject v)
        {
            if (v is Button b) return b;
            var count = VisualTreeHelper.GetChildrenCount(v);
            for (var i = 0; i < count; i++)
            {
                var found = FindButton(VisualTreeHelper.GetChild(v, i));
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Слот чипа в координатах RootsList (перенос позиции контейнера из его системы).</summary>
        private Rect? RootChipRect(string path)
        {
            var btn = RootChipButton(path);
            if (btn == null) return null;
            var origin = btn.TranslatePoint(new Point(0, 0), RootsList);
            return new Rect(origin, btn.RenderSize);
        }

        /// <summary>Полупрозрачная копия перетаскиваемого чипа, следующая за курсором.</summary>
        private sealed class RootChipGhost : Adorner
        {
            private readonly VisualBrush _brush;
            public readonly Size Size;
            public Point Position;

            public RootChipGhost(UIElement adorned, UIElement chip) : base(adorned)
            {
                _brush = new VisualBrush(chip) { Opacity = 0.65 };
                Size = chip.RenderSize;
                IsHitTestVisible = false;
            }

            protected override void OnRender(DrawingContext dc) =>
                dc.DrawRectangle(_brush, null, new Rect(Position, Size));
        }

        // ---- Перетаскивание плиток приложений: тот же паттерн, что у чипов корней ----

        private OverlayTile? _tileDragTile;
        private Point _tileDragStart;
        private bool _tileDragging;
        private bool _tileDragMoved;
        private RootChipGhost? _tileGhost;
        private int _tileLastInsert = -1;

        /// <summary>Старт потенциального драга плитки. При активном поисковом фильтре драг запрещён:
        /// виден лишь поднабор — перетаскивание перемешало бы полный порядок.</summary>
        private void AppTile_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (SearchBox.Text.Trim().Length > 0) return;
            if (AccordionMode) return; // compact: сетка 2 в ряд + аккордеон — перестановка плиток мешает
            if (sender is not FrameworkElement { DataContext: OverlayTile tile }) return;
            _tileDragMoved = false; // прошлый драг мог не встретить Click — не глотаем будущий клик
            _rootDragChip = null;   // один драг за раз
            _tileDragTile = tile;
            _tileDragStart = e.GetPosition(null);
        }

        private void BeginTileDrag(MouseEventArgs e)
        {
            _tileDragging = true;
            _tileDragMoved = true;
            _tileLastInsert = -1;
            Mouse.Capture(this); // Up вне окна тоже дойдёт
            var tileBtn = TileButton(_tileDragTile!);
            if (tileBtn != null)
            {
                // полупрозрачная копия плитки едет за курсором — «взял карточку»
                var layer = AdornerLayer.GetAdornerLayer(AppsList);
                if (layer != null)
                {
                    _tileGhost = new RootChipGhost(AppsList, tileBtn);
                    layer.Add(_tileGhost);
                }
                tileBtn.Opacity = 0.3;
            }
            UpdateTileDrag(e);
        }

        private void UpdateTileDrag(MouseEventArgs e)
        {
            var pos = e.GetPosition(AppsList);
            if (_tileGhost != null)
            {
                _tileGhost.Position = new Point(pos.X - _tileGhost.Size.Width / 2, pos.Y - _tileGhost.Size.Height / 2);
                _tileGhost.InvalidateVisual();
            }

            var over = TileAt(pos);
            if (over == null || ReferenceEquals(over, _tileDragTile)) return;

            // курсор в левой/правой половине плитки-цели задаёт позицию вставки
            var target = TileRect(over);
            var to = TileIndex(over);
            if (target.HasValue && pos.X > target.Value.X + target.Value.Width / 2) to++;
            var from = TileIndex(_tileDragTile);
            if (to > from) to--; // Move-семантика: вставка до смещения
            if (to == from || to == _tileLastInsert) return; // анти-джиттер
            _tileLastInsert = to;
            AppTiles.Move(from, to); // AnimatedWrapPanel плавно разведёт плитки
        }

        private void EndTileDrag()
        {
            _tileDragging = false;
            _tileLastInsert = -1;
            if (_tileGhost != null)
            {
                var layer = AdornerLayer.GetAdornerLayer(AppsList);
                layer?.Remove(_tileGhost);
                _tileGhost = null;
            }
            var tileBtn = _tileDragTile != null ? TileButton(_tileDragTile) : null;
            if (tileBtn != null) tileBtn.Opacity = 1;
        }

        private int TileIndex(OverlayTile tile)
        {
            for (var i = 0; i < AppTiles.Count; i++)
                if (ReferenceEquals(AppTiles[i], tile)) return i;
            return -1;
        }

        /// <summary>Плитка под точкой (координаты AppsList): hit-тест вверх по визуальному дереву до DataContext-плитки.</summary>
        private OverlayTile? TileAt(Point pos)
        {
            if (AppsList.InputHitTest(pos) is not DependencyObject hit) return null;
            while (hit != null)
            {
                if (hit is FrameworkElement { DataContext: OverlayTile tile }) return tile;
                hit = VisualTreeHelper.GetParent(hit);
            }
            return null;
        }

        /// <summary>Кнопка плитки (контейнер ItemsControl → первый Button шаблона).</summary>
        private Button? TileButton(OverlayTile tile)
        {
            if (AppsList.ItemContainerGenerator.ContainerFromItem(tile) is not DependencyObject container) return null;
            return FindButton(container);
        }

        /// <summary>Слот плитки в координатах AppsList (TranslatePoint учитывает прокрутку ScrollViewer).</summary>
        private Rect? TileRect(OverlayTile tile)
        {
            var btn = TileButton(tile);
            if (btn == null) return null;
            var origin = btn.TranslatePoint(new Point(0, 0), AppsList);
            return new Rect(origin, btn.RenderSize);
        }
    }
}
