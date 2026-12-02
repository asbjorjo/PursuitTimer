namespace PursuitTimer
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
        }

#nullable enable
        protected override Window CreateWindow(IActivationState? activationState)
        {
            return new Window(new AppShell());
        }
#nullable disable

        // Live timing keeps a stream open only while the app is in use.
        protected override void OnSleep()
        {
            WeakReferenceMessenger.Default.Send(new AppForegroundChangedMessage(false));
        }

        protected override void OnResume()
        {
            WeakReferenceMessenger.Default.Send(new AppForegroundChangedMessage(true));
        }
    }
}