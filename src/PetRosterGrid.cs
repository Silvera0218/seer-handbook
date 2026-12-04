using System;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

public sealed partial class Handbook
{
    ItemsPanelTemplate directoryPanel, rosterPanel;
    DataTemplate directoryTemplate, rosterTemplate;
    Style directoryItemStyle, rosterItemStyle;
    bool showingRoster;

    void SetRosterLayout(bool pets)
    {
        if (rosterPanel == null)
        {
            directoryPanel = results.ItemsPanel;
            directoryTemplate = results.ItemTemplate;
            directoryItemStyle = results.ItemContainerStyle;
            rosterPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(PetRosterPanel)));
            rosterTemplate = (DataTemplate)XamlReader.Parse(
                @"<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>
                    <StackPanel Margin='2,3' VerticalAlignment='Center'>
                        <Border Height='52' CornerRadius='8' Background='#F3F4F8' Margin='1,0,1,3'>
                            <Image Style='{DynamicResource ThumbnailStyle}' Stretch='Uniform'
                                   RenderOptions.BitmapScalingMode='HighQuality'/>
                        </Border>
                        <TextBlock Text='{Binding Title}' TextAlignment='Center' FontSize='12' FontWeight='SemiBold'
                                   TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
                    </StackPanel>
                </DataTemplate>");
            rosterItemStyle = (Style)XamlReader.Parse(
                @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ListBoxItem'>
                    <Setter Property='Margin' Value='2,2'/>
                    <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
                    <Setter Property='VerticalContentAlignment' Value='Center'/>
                    <Setter Property='Foreground' Value='#1C1C1E'/>
                    <Setter Property='AutomationProperties.Name' Value='{Binding Title}'/>
                    <Setter Property='ToolTip' Value='{Binding Title}'/>
                    <Setter Property='Cursor' Value='Hand'/>
                    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'>
                        <Border Name='Tile' Background='White' CornerRadius='10' BorderThickness='1' BorderBrush='#E0E2E9'>
                            <ContentPresenter HorizontalAlignment='Stretch' VerticalAlignment='Center'/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Tile' Property='Background' Value='#F1F6FF'/></Trigger>
                            <Trigger Property='IsSelected' Value='True'>
                                <Setter TargetName='Tile' Property='Background' Value='#E6F1FF'/>
                                <Setter TargetName='Tile' Property='BorderBrush' Value='#1670C8'/>
                                <Setter Property='Foreground' Value='#0055AD'/>
                            </Trigger>
                            <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Tile' Property='BorderBrush' Value='#0064D2'/></Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate></Setter.Value></Setter>
                </Style>");
            results.PreviewKeyDown += MoveRosterSelection;
        }
        if (pets == showingRoster) return;
        showingRoster = pets;
        results.ItemsPanel = pets ? rosterPanel : directoryPanel;
        results.ItemTemplate = pets ? rosterTemplate : directoryTemplate;
        results.ItemContainerStyle = pets ? rosterItemStyle : directoryItemStyle;
    }

    void MoveRosterSelection(object sender, KeyEventArgs e)
    {
        if (!showingRoster || results.Items.Count == 0 || Keyboard.Modifiers != ModifierKeys.None) return;
        var current = results.ItemContainerGenerator.ContainerFromIndex(results.SelectedIndex) as UIElement;
        var panel = current == null ? null : VisualTreeHelper.GetParent(current) as PetRosterPanel;
        if (panel == null) return;
        int next = results.SelectedIndex;
        switch (e.Key)
        {
            case Key.Left: next--; break;
            case Key.Right: next++; break;
            case Key.Up: next -= panel.Columns; break;
            case Key.Down: next += panel.Columns; break;
            default: return;
        }
        e.Handled = true;
        next = Math.Max(0, Math.Min(results.Items.Count - 1, next));
        if (next == results.SelectedIndex) return;
        results.SelectedIndex = next;
        results.ScrollIntoView(results.SelectedItem);
        results.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
            var item = results.ItemContainerGenerator.ContainerFromIndex(next) as UIElement;
            if (item != null && results.IsKeyboardFocusWithin && results.SelectedIndex == next) item.Focus();
        }));
    }
}

// The same ListBox owns selection, item automation and ScrollIntoView in every
// directory. Only the pet page packs containers into rows. Scroll units are DIPs.
public sealed class PetRosterPanel : VirtualizingPanel, IScrollInfo
{
    const double RowHeight = 82;
    double viewportWidth, viewportHeight, extentHeight, offset, cellWidth;
    int columns = 2;

    public int Columns { get { return columns; } }
    public double ExtentWidth { get { return viewportWidth; } }
    public double ExtentHeight { get { return extentHeight; } }
    public double ViewportWidth { get { return viewportWidth; } }
    public double ViewportHeight { get { return viewportHeight; } }
    public double HorizontalOffset { get { return 0; } }
    public double VerticalOffset { get { return offset; } }
    public bool CanHorizontallyScroll { get; set; }
    public bool CanVerticallyScroll { get; set; }
    public ScrollViewer ScrollOwner { get; set; }

    protected override Size MeasureOverride(Size available)
    {
        var owner = ItemsControl.GetItemsOwner(this);
        if (owner == null) return new Size();
        int count = owner.Items.Count;
        double width = double.IsInfinity(available.Width) ? Math.Max(1, owner.ActualWidth) : available.Width;
        double height = double.IsInfinity(available.Height) ? Math.Max(RowHeight, owner.ActualHeight) : available.Height;
        int previousColumns = columns;
        columns = width >= 228 ? 3 : 2;
        cellWidth = width / columns;
        double content = ((count + columns - 1) / columns) * RowHeight;
        double requested = offset;
        if (columns != previousColumns && viewportHeight > 0 && count > 0)
        {
            // Preserve the top item on reflow and keep a visible selection in view.
            int firstVisible = (int)(offset / RowHeight) * previousColumns;
            requested = firstVisible / columns * RowHeight + offset % RowHeight;
            var list = owner as ListBox;
            int selected = list == null ? -1 : list.SelectedIndex;
            double oldSelectedTop = selected / previousColumns * RowHeight;
            if (selected >= 0 && oldSelectedTop >= offset && oldSelectedTop + RowHeight <= offset + viewportHeight)
            {
                double selectedTop = selected / columns * RowHeight;
                requested = Math.Min(requested, selectedTop);
                requested = Math.Max(requested, selectedTop + RowHeight - height);
            }
        }
        double adjusted = Math.Max(0, Math.Min(requested, Math.Max(0, content - height)));
        if (width != viewportWidth || height != viewportHeight || content != extentHeight || offset != adjusted)
        {
            viewportWidth = width;
            viewportHeight = height;
            extentHeight = content;
            offset = adjusted;
            if (ScrollOwner != null) ScrollOwner.InvalidateScrollInfo();
        }
        int first = Math.Max(0, (int)(offset / RowHeight) - 1) * columns;
        int end = Math.Min(count, ((int)Math.Ceiling((offset + height) / RowHeight) + 1) * columns);
        // Access InternalChildren before asking WPF for the items-host generator.
        var children = InternalChildren;
        var generator = ItemContainerGenerator;
        var recycling = generator as IRecyclingItemContainerGenerator;
        for (int i = children.Count - 1; i >= 0; i--)
        {
            var position = new GeneratorPosition(i, 0);
            int index = generator.IndexFromGeneratorPosition(position);
            if (index >= first && index < end) continue;
            if (recycling != null) recycling.Recycle(position, 1);
            else generator.Remove(position, 1);
            RemoveInternalChildRange(i, 1);
        }
        if (first < end)
        {
            var start = generator.GeneratorPositionFromIndex(first);
            int childIndex = start.Offset == 0 ? start.Index : start.Index + 1;
            using (generator.StartAt(start, GeneratorDirection.Forward, true))
            {
                for (int i = first; i < end; i++, childIndex++)
                {
                    bool newlyRealized;
                    var child = (UIElement)generator.GenerateNext(out newlyRealized);
                    if (newlyRealized || childIndex >= children.Count || children[childIndex] != child)
                    {
                        if (childIndex == children.Count) AddInternalChild(child);
                        else InsertInternalChild(childIndex, child);
                        generator.PrepareItemContainer(child);
                    }
                    child.Measure(new Size(cellWidth, RowHeight));
                }
            }
        }
        return new Size(width, Math.Min(height, content));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var children = InternalChildren;
        for (int i = 0; i < children.Count; i++)
        {
            int index = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
            if (index >= 0) children[i].Arrange(new Rect(index % columns * cellWidth, index / columns * RowHeight - offset, cellWidth, RowHeight));
        }
        return finalSize;
    }

    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        // On reset WPF has already removed the generator mappings and recycled
        // visual rows must be detached. A removal/replacement affects its old slots.
        if (args.Action == NotifyCollectionChangedAction.Reset)
        {
            if (InternalChildren.Count > 0) RemoveInternalChildRange(0, InternalChildren.Count);
            offset = 0;
        }
        else if (args.ItemUICount > 0 && args.Action != NotifyCollectionChangedAction.Add)
        {
            int index = args.Action == NotifyCollectionChangedAction.Move ? args.OldPosition.Index : args.Position.Index;
            if (index >= 0 && index < InternalChildren.Count)
                RemoveInternalChildRange(index, Math.Min(args.ItemUICount, InternalChildren.Count - index));
        }
        InvalidateMeasure();
        base.OnItemsChanged(sender, args);
    }

    protected override void BringIndexIntoView(int index)
    {
        if (index < 0) return;
        double top = index / columns * RowHeight;
        if (top < offset) SetVerticalOffset(top);
        else if (top + RowHeight > offset + viewportHeight) SetVerticalOffset(top + RowHeight - viewportHeight);
    }

    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        if (visual == null || visual == this || !IsAncestorOf(visual)) return Rect.Empty;
        var child = (DependencyObject)visual;
        while (VisualTreeHelper.GetParent(child) != this) child = VisualTreeHelper.GetParent(child);
        var owner = ItemsControl.GetItemsOwner(this);
        int index = owner == null ? -1 : owner.ItemContainerGenerator.IndexFromContainer(child);
        if (index < 0) return Rect.Empty;
        BringIndexIntoView(index);
        return new Rect(index % columns * cellWidth, index / columns * RowHeight - offset, cellWidth, RowHeight);
    }

    public void SetVerticalOffset(double value)
    {
        if (double.IsNaN(value)) return;
        double adjusted = Math.Max(0, Math.Min(Math.Max(0, extentHeight - viewportHeight), value));
        if (adjusted == offset) return;
        offset = adjusted;
        if (ScrollOwner != null) ScrollOwner.InvalidateScrollInfo();
        InvalidateMeasure();
    }
    public void LineUp() { SetVerticalOffset(offset - RowHeight); }
    public void LineDown() { SetVerticalOffset(offset + RowHeight); }
    public void MouseWheelUp() { SetVerticalOffset(offset - RowHeight * 3); }
    public void MouseWheelDown() { SetVerticalOffset(offset + RowHeight * 3); }
    public void PageUp() { SetVerticalOffset(offset - viewportHeight); }
    public void PageDown() { SetVerticalOffset(offset + viewportHeight); }
    public void LineLeft() {}
    public void LineRight() {}
    public void MouseWheelLeft() {}
    public void MouseWheelRight() {}
    public void PageLeft() {}
    public void PageRight() {}
    public void SetHorizontalOffset(double value) {}
}
