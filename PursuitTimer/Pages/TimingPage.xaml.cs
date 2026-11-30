namespace PursuitTimer.Pages;

public partial class TimingPage : ContentPage
{
    TimingPageModel model => (TimingPageModel)BindingContext;

    // The size of the largest timing text at the measurer's font size, measured once.
    private Size _textSize;

	public TimingPage()
	{
		InitializeComponent();

        // Native views exist from here on, so the texts can be measured if they could not be before.
        Loaded += (_, _) => FitText(TimingArea.Width, TimingArea.Height);
	}

    protected override void OnBindingContextChanged()
    {
        model.InitSession();
    }

    private void OnTimingAreaSizeChanged(object sender, EventArgs e)
    {
        FitText(TimingArea.Width, TimingArea.Height);
    }

    private void FitText(double width, double height)
    {
        if (width <= 0 || height <= 0) return;

        if (_textSize.Width <= 0 || _textSize.Height <= 0)
        {
            _textSize = MeasureSamples();
        }

        model.FitText(width, height, _textSize, Measurer.FontSize);
    }

    private Size MeasureSamples()
    {
        double width = 0;
        double height = 0;

        foreach (string sample in model.SizingSamples)
        {
            Measurer.Text = sample;
            Size size = Measurer.Measure(double.PositiveInfinity, double.PositiveInfinity);

            width = Math.Max(width, size.Width);
            height = Math.Max(height, size.Height);
        }

        Measurer.Text = string.Empty;

        return new Size(width, height);
    }

    protected override void OnAppearing()
    {
        model.Appearing();
        this.ShowChanges();
    }

    protected override void OnDisappearing()
    {
        model.Disappearing();
    }
}