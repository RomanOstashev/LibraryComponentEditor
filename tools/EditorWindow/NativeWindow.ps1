Add-Type -Namespace LceTests -Name NativeWindow -MemberDefinition @'
[DllImport("user32.dll")]
public static extern IntPtr GetWindow(IntPtr window, uint command);
[DllImport("user32.dll", CharSet = CharSet.Unicode)]
public static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int capacity);
[DllImport("user32.dll")]
public static extern IntPtr GetDlgItem(IntPtr dialog, int controlId);
[DllImport("user32.dll")]
public static extern bool PostMessage(IntPtr window, uint message, IntPtr first, IntPtr second);
[DllImport("user32.dll", CharSet = CharSet.Unicode)]
public static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr first, IntPtr second);
[DllImport("user32.dll", CharSet = CharSet.Unicode)]
public static extern int GetWindowLong(IntPtr window, int index);
public static void StopOnWorker(object plugin)
{
    Exception failure = null;
    var worker = new System.Threading.Thread(() =>
    {
        try { plugin.GetType().GetMethod("Stop").Invoke(plugin, null); }
        catch (Exception error) { failure = error.GetBaseException(); }
    });
    worker.Start();
    worker.Join();
    if (failure != null)
        throw new InvalidOperationException("The plug-in could not stop from a worker thread.", failure);
}
'@
