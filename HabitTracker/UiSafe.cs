using _Microsoft.Android.Resource.Designer;
using Android.Content;
using Android.Views;
using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;
using Google.Android.Material.Snackbar;

namespace HabitTracker;

// Runs fire-and-forget async work from UI event handlers. An exception thrown
// after the first await in a raw `async void` handler propagates to the
// synchronization context and crashes the process; routing handlers through
// here catches it instead, logging and showing a generic error toast.
public static class UiSafe
{
    private const string LogTag = "HabitTracker";

    public static async void Run(Context? context, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(LogTag, ex.ToString());
            try
            {
                if (context != null)
                    Toast.MakeText(context, ResourceConstant.String.generic_error, ToastLength.Short)?.Show();
            }
            catch
            {
                // The toast is best-effort; never let error reporting throw
            }
        }
    }

    // A snackbar with an Undo action, shown above the bottom navigation bar
    public static void ShowUndo(AndroidX.Fragment.App.Fragment fragment, string message, Func<Task> undo)
    {
        var root = fragment.View;
        var activity = fragment.Activity;
        if (root == null || activity == null) return;
        activity.RunOnUiThread(() =>
        {
            var snackbar = Snackbar.Make(root, message, Snackbar.LengthLong);
            snackbar.SetAction(activity.GetString(ResourceConstant.String.undo), _ => Run(activity, undo));
            var navigation = activity.FindViewById(ResourceConstant.Id.bottom_navigation);
            if (navigation != null) snackbar.SetAnchorView(navigation);
            snackbar.Show();
        });
    }
}

// Custom TalkBack actions, offered as alternatives to swipe and drag gestures
public static class A11y
{
    public static void AddAction(View view, string label, Func<bool> perform) =>
        ViewCompat.AddAccessibilityAction(view, new Java.Lang.String(label), new Command(perform));

    private class Command(Func<bool> perform) : Java.Lang.Object, IAccessibilityViewCommand
    {
        public bool Perform(View view, AccessibilityViewCommandCommandArguments? arguments) => perform();
    }
}
