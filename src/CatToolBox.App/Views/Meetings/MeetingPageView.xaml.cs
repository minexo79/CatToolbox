using System.Collections.Specialized;
using System.Windows.Controls;
using System.Windows.Threading;
using CatToolBox.App.ViewModels.Meetings;

namespace CatToolBox.App.Views.Meetings;

public partial class MeetingPageView : UserControl
{
    public MeetingPageView()
    {
        InitializeComponent();
        // Keep the newest sentence in sight.
        ((INotifyCollectionChanged)Transcript.Items).CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Add)
                Transcript.ScrollIntoView(Transcript.Items[^1]);
        };

        // The meters are read only while they can be seen. Meetings saved or removed outside show up on the next visit.
        var meters = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        meters.Tick += (_, _) =>
        {
            if (Tabs.SelectedIndex == 1 && DataContext is MeetingPageViewModel page)
                page.RefreshAudio();
        };
        Loaded += (_, _) =>
        {
            meters.Start();
            (DataContext as MeetingPageViewModel)?.LoadMeetings();
        };
        Unloaded += (_, _) => meters.Stop();
    }
}
