using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using FluentAssertions;
using Labz.App.Resources;
using Labz.App.ViewModels;
using Labz.App.Views;
using Labz.Modules.Circuits;

namespace Labz.App.Tests;

public class SchematicViewLoadTests
{
    [Fact]
    public void Schematic_tab_loads_and_shows_resx_column_headers()
    {
        RunOnSta(() =>
        {
            var culture = CultureInfo.GetCultureInfo("pt-BR");
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            if (Application.Current is null)
            {
                new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            }

            var session = SchematicSession.CreateBlank("Teste", DateTimeOffset.UnixEpoch);
            // The controller schedules a background solve. Hold it past this test so a
            // refresh cannot touch bound collections off the UI thread while the view is open.
            var calculator = new LiveSolveController(new DirectMainThread(), TimeSpan.FromMinutes(10));
            var results = new ResultsViewModel(session, calculator);
            var schematic = new SchematicViewModel(session, results);

            Show(new SchematicView { DataContext = schematic }, view =>
            {
                view.IsLoaded.Should().BeTrue();
                view.ActualHeight.Should().BeGreaterThan(0);
                HeadersShouldMatchResx(view);
            });

            Show(LoadFromTemplate<SchematicView>(schematic), view =>
            {
                view.ApplyTemplate();
                view.UpdateLayout();
                HeadersShouldMatchResx(view);
            });

            Show(new ResultsView { DataContext = results }, view =>
            {
                view.IsLoaded.Should().BeTrue();
                HeadersShouldMatchResx(view);
            });

            Dispatcher.CurrentDispatcher.InvokeShutdown();
        });
    }

    private static void HeadersShouldMatchResx(FrameworkElement view)
    {
        Headers(view).Should().Equal(
            Strings.ColumnId,
            Strings.ColumnType,
            Strings.ColumnVoltage,
            Strings.ColumnCurrent,
            Strings.ColumnPower,
            Strings.ColumnRating);
    }

    private static void Show<TView>(TView view, Action<TView> assert) where TView : FrameworkElement
    {
        var window = new Window
        {
            Content = view,
            Width = 1200,
            Height = 760,
            ShowActivated = false,
            ShowInTaskbar = false,
            WindowStyle = WindowStyle.None,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 0,
            Top = 0,
        };

        window.Show();
        try
        {
            view.Measure(new Size(1200, 760));
            view.Arrange(new Rect(0, 0, 1200, 760));
            view.UpdateLayout();
            window.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ContextIdle);
            assert(view);
        }
        finally
        {
            window.Close();
        }
    }

    private static TView LoadFromTemplate<TView>(object viewModel) where TView : FrameworkElement
    {
        _ = typeof(TView).Assembly;
        var template = (DataTemplate)XamlReader.Parse(
            "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
            "xmlns:views=\"clr-namespace:Labz.App.Views;assembly=Labz.App\">" +
            "<views:" + typeof(TView).Name + " />" +
            "</DataTemplate>");
        var view = (TView)template.LoadContent();
        view.DataContext = viewModel;
        return view;
    }

    private static object[] Headers(FrameworkElement view)
    {
        var list = FindDescendant<ListView>(view);
        if (list?.View is GridView gridView)
        {
            return gridView.Columns.Select(column => column.Header).ToArray();
        }

        var dataGrid = FindDescendant<DataGrid>(view);
        dataGrid.Should().NotBeNull("the view should contain a results table");
        return dataGrid!.Columns.Select(column => column.Header).ToArray();
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        return FindDescendant<T>(root, new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance));
    }

    private static T? FindDescendant<T>(DependencyObject root, HashSet<DependencyObject> visited) where T : DependencyObject
    {
        if (!visited.Add(root))
        {
            return null;
        }

        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject node)
            {
                continue;
            }

            if (node is T found)
            {
                return found;
            }

            var logical = FindDescendant<T>(node, visited);
            if (logical is not null)
            {
                return logical;
            }
        }

        if (root is not Visual)
        {
            return null;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < count; index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T found)
            {
                return found;
            }

            var visual = FindDescendant<T>(child, visited);
            if (visual is not null)
            {
                return visual;
            }
        }

        return null;
    }

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(60)))
        {
            throw new TimeoutException("Schematic view load test did not finish within 60 seconds.");
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
