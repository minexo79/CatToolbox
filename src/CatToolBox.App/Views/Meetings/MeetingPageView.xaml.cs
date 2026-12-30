using System.Collections.Specialized;
using System.Windows.Controls;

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
    }
}
