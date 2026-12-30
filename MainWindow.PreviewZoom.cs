using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace REViceEditor;

public partial class MainWindow
{
    public const double MinPreviewZoom = 1.0;
    public const double MaxPreviewZoom = 8.0;
    private const double PreviewZoomStepBase = 1.18;

    private double _previewZoom = MinPreviewZoom;
    private double _previewPanX;
    private double _previewPanY;
    private Size _lastPreviewViewportSize;

    public double PreviewZoom => _previewZoom;
    public Point PreviewPan => new(_previewPanX, _previewPanY);

    private bool IsAnyOverlayOpenForPreviewZoom() =>
        ExportProgressModalOverlay.Visibility == Visibility.Visible ||
        SaveVideoModalOverlay.Visibility == Visibility.Visible ||
        SaveFrameModalOverlay.Visibility == Visibility.Visible ||
        AdjustSpeedModalOverlay.Visibility == Visibility.Visible ||
        CustomCropModalOverlay.Visibility == Visibility.Visible ||
        CustomValueModalOverlay.Visibility == Visibility.Visible ||
        AddVideoModalOverlay.Visibility == Visibility.Visible ||
        CancelConfirmOverlay.Visibility == Visibility.Visible ||
        OpenConfirmOverlay.Visibility == Visibility.Visible ||
        MainMenuPopupOverlay.Visibility == Visibility.Visible ||
        ContextMenuOverlay.Visibility == Visibility.Visible;

    private void OnPreviewStageMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!HasPreviewMedia || IsEmptyMode || IsAnyOverlayOpenForPreviewZoom() || e.Delta == 0)
            return;

        Point anchor = e.GetPosition(PreviewViewport);
        ApplyPreviewZoomWheel(e.Delta, anchor);
        e.Handled = true;
    }

    public void ApplyPreviewZoomWheel(int delta, Point anchorInViewport)
    {
        if (delta == 0) return;
        double factor = Math.Pow(PreviewZoomStepBase, delta / 120.0);
        SetPreviewZoom(_previewZoom * factor, anchorInViewport);
    }

    public void SetPreviewZoom(double zoom, Point? anchorInViewport = null)
    {
        double vw = PreviewViewport.ActualWidth;
        double vh = PreviewViewport.ActualHeight;
        double nextZoom = Math.Clamp(zoom, MinPreviewZoom, MaxPreviewZoom);
        if (nextZoom <= MinPreviewZoom + 0.001)
        {
            ResetPreviewZoom();
            return;
        }

        double prevZoom = _previewZoom;
        Point anchor = anchorInViewport ?? new Point(vw / 2.0, vh / 2.0);
        double ratio = nextZoom / prevZoom;
        double nextPanX = anchor.X - (anchor.X - _previewPanX) * ratio;
        double nextPanY = anchor.Y - (anchor.Y - _previewPanY) * ratio;

        _previewZoom = nextZoom;
        (_previewPanX, _previewPanY) = ClampPreviewPan(nextPanX, nextPanY, nextZoom, vw, vh);
        ApplyPreviewZoomTransform();
    }

    public void ResetPreviewZoom()
    {
        if (Math.Abs(_previewZoom - MinPreviewZoom) < 0.0001 &&
            Math.Abs(_previewPanX) < 0.01 &&
            Math.Abs(_previewPanY) < 0.01)
        {
            return;
        }
        _previewZoom = MinPreviewZoom;
        _previewPanX = 0;
        _previewPanY = 0;
        ApplyPreviewZoomTransform();
    }

    private static (double X, double Y) ClampPreviewPan(double panX, double panY, double zoom, double vw, double vh)
    {
        if (zoom <= MinPreviewZoom + 0.001 || vw <= 0 || vh <= 0)
            return (0, 0);

        double minX = vw * (1.0 - zoom);
        double minY = vh * (1.0 - zoom);
        return (Math.Clamp(panX, minX, 0), Math.Clamp(panY, minY, 0));
    }

    private void ApplyPreviewZoomTransform()
    {
        if (PreviewZoomScale == null || PreviewZoomTranslate == null) return;
        PreviewZoomScale.ScaleX = _previewZoom;
        PreviewZoomScale.ScaleY = _previewZoom;
        PreviewZoomTranslate.X = _previewPanX;
        PreviewZoomTranslate.Y = _previewPanY;
        UpdatePreviewViewportClip();
        UpdatePreviewCropOverlay();
    }

    private void UpdatePreviewViewportClip()
    {
        if (PreviewViewport == null) return;
        double w = PreviewViewport.ActualWidth;
        double h = PreviewViewport.ActualHeight;
        if (w <= 0 || h <= 0)
        {
            PreviewViewport.Clip = null;
            return;
        }
        PreviewViewport.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 12, 12);
    }

    private void OnPreviewViewportSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double vw = e.NewSize.Width;
        double vh = e.NewSize.Height;
        if (_previewZoom > MinPreviewZoom + 0.001 && _lastPreviewViewportSize.Width > 0 && _lastPreviewViewportSize.Height > 0 && vw > 0 && vh > 0)
        {
            double scaleX = vw / _lastPreviewViewportSize.Width;
            double scaleY = vh / _lastPreviewViewportSize.Height;
            (_previewPanX, _previewPanY) = ClampPreviewPan(_previewPanX * scaleX, _previewPanY * scaleY, _previewZoom, vw, vh);
            ApplyPreviewZoomTransform();
        }
        else
        {
            UpdatePreviewViewportClip();
        }
        _lastPreviewViewportSize = e.NewSize;
    }

    internal Rect ApplyPreviewZoomToRect(Rect localRect) => new(
        localRect.X * _previewZoom + _previewPanX,
        localRect.Y * _previewZoom + _previewPanY,
        localRect.Width * _previewZoom,
        localRect.Height * _previewZoom);
}
