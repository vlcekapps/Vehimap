// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Vehimap.Desktop.Views;

internal static class DialogLayout
{
    public static void ProtectDraftOnOwnerClose(Window window)
    {
        // Avalonia asks children first. Closing the owner is not consent to discard a draft.
        window.Closing += (_, e) =>
        {
            if (e.CloseReason == WindowCloseReason.OwnerWindowClosing)
                e.Cancel = true;
        };
    }

    public static void RegisterForm(Window window)
    {
        ProtectDraftOnOwnerClose(window);
        var message = window.GetLogicalDescendants().OfType<ScrollViewer>()
            .Single(viewer => viewer.Classes.Contains("form-message"));
        EnableKeyboardScrolling(message);

        var groups = window.GetLogicalDescendants().OfType<Grid>()
            .Where(grid => grid.Classes.Contains("form-columns"))
            .Select(grid => new FieldGroup(grid, grid.Classes.Contains("bundle-columns") ? 980 : 620))
            .ToArray();
        var scrollPending = false;
        window.Opened += (_, _) => FitWorkingArea(window);
        window.SizeChanged += (_, e) =>
        {
            var narrow = e.NewSize.Width < 620;
            foreach (var group in groups)
                group.Resize(e.NewSize.Width);

            window.Classes.Set("compact", narrow || e.NewSize.Height < 450);
            if (scrollPending || !window.IsVisible)
                return;

            scrollPending = true;
            Dispatcher.UIThread.Post(() =>
            {
                scrollPending = false;
                if (window.FocusManager?.GetFocusedElement() is Control focused && window.IsVisualAncestorOf(focused))
                    focused.BringIntoView();
            }, DispatcherPriority.Loaded);
        };
    }

    public static void EnableKeyboardScrolling(ScrollViewer viewer)
    {
        viewer.ScrollChanged += (_, _) =>
        {
            // Only add a keyboard stop when there is more text to read.
            var scrollable = viewer.Extent.Height > viewer.Viewport.Height + 1;
            viewer.IsTabStop = scrollable;
            viewer.Focusable = scrollable || viewer.IsFocused;
        };
    }

    public static void FitWorkingArea(Window window)
    {
        var screen = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary;
        if (screen is null)
            return;

        var area = screen.WorkingArea;
        var available = area.Size.ToSize(screen.Scaling);
        var frame = window.FrameSize ?? window.ClientSize;
        if (frame.Width <= available.Width && frame.Height <= available.Height)
            return;

        var width = Math.Min(available.Width, frame.Width);
        var height = Math.Min(available.Height, frame.Height);
        window.Width = Math.Max(window.MinWidth, width - (frame.Width - window.ClientSize.Width));
        window.Height = Math.Max(window.MinHeight, height - (frame.Height - window.ClientSize.Height));
        window.Position = new PixelPoint(
            area.X + (int)((area.Width - width * screen.Scaling) / 2),
            area.Y + (int)((area.Height - height * screen.Scaling) / 2));
    }

    // Keep the original controls, bindings, logical order and label relationships.
    // Narrow layouts place each child on its own row in declaration order.
    private sealed class FieldGroup(Grid grid, double breakpoint)
    {
        private bool _stacked;
        private readonly ColumnDefinitions _columns = grid.ColumnDefinitions;
        private readonly RowDefinitions _rows = grid.RowDefinitions;
        private readonly (Control Field, int Row, int Column, int Span, Thickness Margin)[] _fields =
            grid.Children.Select(c => (c, Grid.GetRow(c), Grid.GetColumn(c), Grid.GetColumnSpan(c), c.Margin)).ToArray();

        public void Resize(double width)
        {
            var stacked = width < breakpoint;
            if (_stacked == stacked) return;
            _stacked = stacked;
            grid.ColumnDefinitions = stacked ? new ColumnDefinitions("*") : _columns;
            grid.RowDefinitions = stacked ? new RowDefinitions(string.Join(',', Enumerable.Repeat("Auto", _fields.Length))) : _rows;
            for (var i = 0; i < _fields.Length; i++)
            {
                var (field, row, column, span, margin) = _fields[i];
                Grid.SetRow(field, stacked ? i : row);
                Grid.SetColumn(field, stacked ? 0 : column);
                Grid.SetColumnSpan(field, stacked ? 1 : span);
                field.Margin = stacked ? new Thickness(0, i == 0 ? 0 : field is TextBox or ComboBox ? 5 : 12, 0, 0) : margin;
            }
        }
    }
}
