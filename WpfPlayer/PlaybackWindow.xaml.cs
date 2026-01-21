using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using WpfPlayer.ViewModels;

namespace WpfPlayer
{
    public partial class PlaybackWindow : Window
    {
        private D3DImage _d3dImage;
        private IntPtr _lastSurface = IntPtr.Zero;

        public PlaybackWindow()
        {
            InitializeComponent();
            _d3dImage = new D3DImage();
            VideoImage.Source = _d3dImage;

            this.Loaded += OnLoaded;
            this.Unloaded += OnUnloaded;
            this.Closed += OnClosed;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            CompositionTarget.Rendering += OnRendering;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            CompositionTarget.Rendering -= OnRendering;
        }

        private void OnClosed(object sender, EventArgs e)
        {
            if (DataContext is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }

        private void OnRendering(object sender, EventArgs e)
        {
            if (DataContext is PlaybackViewModel vm && vm.IsPlaying)
            {
                if (_d3dImage.IsFrontBufferAvailable)
                {
                    IntPtr currentSurface = vm.GetSharedSurface();
                    
                    if (currentSurface == IntPtr.Zero) return;

                    _d3dImage.Lock();
                    try
                    {
                        if (currentSurface != _lastSurface)
                        {
                            _d3dImage.SetBackBuffer(D3DResourceType.IDirect3DSurface9, currentSurface);
                            _lastSurface = currentSurface;
                        }

                        if (_d3dImage.PixelWidth > 0)
                        {
                            _d3dImage.AddDirtyRect(new Int32Rect(0, 0, _d3dImage.PixelWidth, _d3dImage.PixelHeight));
                        }
                    }
                    finally
                    {
                        _d3dImage.Unlock();
                    }
                }
            }
            else
            {
                if (_lastSurface != IntPtr.Zero)
                {
                    _d3dImage.Lock();
                    _d3dImage.SetBackBuffer(D3DResourceType.IDirect3DSurface9, IntPtr.Zero);
                    _lastSurface = IntPtr.Zero;
                    _d3dImage.Unlock();
                }
            }
        }
    }
}
