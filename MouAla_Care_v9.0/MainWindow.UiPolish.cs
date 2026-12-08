using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MouAlaCare
{
    public partial class MainWindow
    {
        private CancellationTokenSource _toastCts;

        /// <summary>
        /// Displays a non-blocking animated toast notification in the bottom corner.
        /// </summary>
        public async Task ShowToastAsync(string message, bool isError = false, int durationMs = 3000)
        {
            if (ToastBorder == null || ToastMessage == null || ToastIcon == null) return;

            _toastCts?.Cancel();
            _toastCts = new CancellationTokenSource();
            var token = _toastCts.Token;

            await Dispatcher.InvokeAsync(() =>
            {
                ToastMessage.Text = message;
                ToastIcon.Text = isError ? "✕" : "✓";
                var accentBrush = (Brush)(TryFindResource(isError ? "BadBrush" : "GoodBrush")
                    ?? new SolidColorBrush(isError ? Color.FromRgb(239, 68, 68) : Color.FromRgb(34, 197, 94)));
                ToastIcon.Foreground = accentBrush;
                ToastBorder.BorderBrush = accentBrush;
                ToastBorder.Visibility = Visibility.Visible;

                var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200));
                ToastBorder.BeginAnimation(OpacityProperty, fadeIn);
            });

            try
            {
                await Task.Delay(durationMs, token);
                await Dispatcher.InvokeAsync(() =>
                {
                    var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(300));
                    fadeOut.Completed += (_, __) =>
                    {
                        if (!token.IsCancellationRequested)
                            ToastBorder.Visibility = Visibility.Collapsed;
                    };
                    ToastBorder.BeginAnimation(OpacityProperty, fadeOut);
                });
            }
            catch (TaskCanceledException)
            {
                // Replaced by a newer toast notification
            }
        }

        /// <summary>
        /// Fire-and-forget overload for synchronous event handlers.
        /// </summary>
        public void ShowToast(string message, bool isError = false, int durationMs = 3000)
        {
            _ = ShowToastAsync(message, isError, durationMs);
        }

        /// <summary>
        /// Updates a status ProgressBar (and optional value label) with dynamic health coloring:
        /// Green (&lt; 60%), Amber (60% - 84%), Red (&gt;= 85%).
        /// </summary>
        private void UpdateStatusCard(ProgressBar bar, TextBlock label, double percentage, string unit = "%", bool updateLabelText = true)
        {
            double clamped = Math.Max(0, Math.Min(100, percentage));

            Brush statusBrush;
            if (clamped >= 85)
                statusBrush = (Brush)(TryFindResource("BadBrush") ?? new SolidColorBrush(Color.FromRgb(239, 68, 68)));
            else if (clamped >= 60)
                statusBrush = (Brush)(TryFindResource("WarnBrush") ?? new SolidColorBrush(Color.FromRgb(245, 158, 11)));
            else
                statusBrush = (Brush)(TryFindResource("GoodBrush") ?? new SolidColorBrush(Color.FromRgb(34, 197, 94)));

            if (bar != null)
            {
                bar.Value = clamped;
                bar.Foreground = statusBrush;
            }

            if (label != null)
            {
                if (updateLabelText)
                    label.Text = $"{clamped:N0}{unit}";
                label.Foreground = statusBrush;
            }
        }

        /// <summary>
        /// Runs an asynchronous operation while displaying the centered loading overlay.
        /// </summary>
        private async Task RunWithLoadingAsync(string statusText, Func<Task> action)
        {
            if (LoadingOverlay != null && LoadingText != null)
            {
                LoadingText.Text = statusText;
                LoadingOverlay.Visibility = Visibility.Visible;
            }
            try
            {
                await action();
            }
            finally
            {
                if (LoadingOverlay != null)
                    LoadingOverlay.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>
        /// Runs an asynchronous operation with a return value while displaying the centered loading overlay.
        /// </summary>
        private async Task<T> RunWithLoadingAsync<T>(string statusText, Func<Task<T>> action)
        {
            if (LoadingOverlay != null && LoadingText != null)
            {
                LoadingText.Text = statusText;
                LoadingOverlay.Visibility = Visibility.Visible;
            }
            try
            {
                return await action();
            }
            finally
            {
                if (LoadingOverlay != null)
                    LoadingOverlay.Visibility = Visibility.Collapsed;
            }
        }
    }
}
