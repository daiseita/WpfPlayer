using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using WpfPlayer.Vca;

namespace WpfPlayer.Vca
{
    public class VcaStateManager : IDisposable
    {
        public event Action<VcaFrameWrapper>? VcaFrameReady;

        private readonly ConcurrentDictionary<uint, DataModels.TrackedObject> _liveObjects = new();
        private DataModels.CounterUpdate? _lastCounterUpdate;
        private DataModels.FireAlarmFlags? _lastFireAlarm;
        private DataModels.CrowdDensityInfo? _lastCrowdDensity;
        private (int Width, int Height) _vcaResolution;
        private (int Width, int Height) _videoResolution;

        private readonly Timer _cleanupTimer;
        private readonly object _stateLock = new object();

        public VcaStateManager()
        {
            _cleanupTimer = new Timer(CleanupStaleObjects, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        }

        public void SetVcaResolution(int width, int height)
        {
            if (width > 7680 || height > 4320 || width == 32768 || height == 32768)
            {
                Debug.WriteLine($"[VcaStateManager] Received invalid VCA resolution: {width}x{height}. Assuming 1:1 scale.");
                _vcaResolution = (0, 0);
            }
            else
            {
                _vcaResolution = (width, height);
            }
        }

        public void SetVideoResolution(int width, int height)
        {
            _videoResolution = (width, height);
        }

        public void ProcessFrameInfo(DataModels.FrameInfoData frameInfo)
        {
            SetVcaResolution(frameInfo.Width, frameInfo.Height);
        }

        public void ProcessObjectUpdated(DataModels.TrackedObject obj)
        {
            obj.LastUpdated = DateTime.UtcNow;
            _liveObjects[obj.Id] = obj;
            ComposeAndRaiseVcaFrame();
        }

        public void ProcessObjectRemoved(uint objectId)
        {
            if (_liveObjects.TryRemove(objectId, out _))
            {
                ComposeAndRaiseVcaFrame();
            }
        }

        public void ProcessCounterUpdate(DataModels.CounterUpdate update)
        {
            _lastCounterUpdate = update;
            ComposeAndRaiseVcaFrame();
        }

        public void ProcessFireAlarm(DataModels.FireAlarmFlags flags)
        {
            _lastFireAlarm = flags;
            ComposeAndRaiseVcaFrame();
        }

        public void ProcessCrowdDensity(DataModels.CrowdDensityInfo info)
        {
            _lastCrowdDensity = info;
            ComposeAndRaiseVcaFrame();
        }

        private void ComposeAndRaiseVcaFrame()
        {
            var frame = new VcaFrameWrapper();
            lock (_stateLock)
            {
                if (_videoResolution.Width == 0) return;

                float scaleX = 1.0f;
                float scaleY = 1.0f;
                if (_vcaResolution.Width > 0 && _vcaResolution.Height > 0)
                {
                    scaleX = (float)_videoResolution.Width / _vcaResolution.Width;
                    scaleY = (float)_videoResolution.Height / _vcaResolution.Height;
                }

                foreach (var vcaObject in _liveObjects.Values.ToList())
                {
                    if (vcaObject.CurrentShape?.Polygon?.Count >= 2)
                    {
                        var contour = new VcaPolylineWrapper();
                        foreach (var point in vcaObject.CurrentShape.Polygon)
                        {
                            contour.Points.Add(new VcaPointWrapper { X = (int)(point.X * scaleX), Y = (int)(point.Y * scaleY) });
                        }
                        frame.ObjectContours.Add(contour);
                      
                        // 1. 預設文字：ID
                        string labelText = $"ID:{vcaObject.Id}";

                        // 2. 檢查是否有分類資訊，且不是 Unknown
                        if (vcaObject.ClassInfo != null &&
                            vcaObject.ClassInfo.ClassType != DataModels.VcaObjectClass.Unknown)
                        {
                            // 3. 將 Enum 轉為字串並附加到文字後
                            // 顯示格式範例: "ID:105 [Person]"
                            labelText += $" [{vcaObject.ClassInfo.ClassType}]";

                            // 如果您想顯示信心指數，也可以改成這樣：
                            // labelText += $" [{vcaObject.ClassInfo.ClassType} {vcaObject.ClassInfo.Certainty}]";
                        }

                        frame.Texts.Add(new VcaTextWrapper
                        {
                            Text = labelText, // 使用組合後的文字

                            // 位置保持不變：在 Bounding Box 左上角往上偏移 15 pixel
                            Position = new VcaPointWrapper
                            {
                                X = (int)(vcaObject.CurrentShape.BoundingBoxPosition.X * scaleX),
                                Y = (int)(vcaObject.CurrentShape.BoundingBoxPosition.Y * scaleY) - 15
                            },
                            FontSize = 15.0f // 可以視需求調整字體大小
                        });
                    }
                    if (vcaObject.Trail?.Count >= 2)
                    {
                        var trail = new VcaPolylineWrapper();
                        foreach (var point in vcaObject.Trail)
                        {
                            trail.Points.Add(new VcaPointWrapper { X = (int)(point.X * scaleX), Y = (int)(point.Y * scaleY) });
                        }
                        frame.ObjectTrails.Add(trail);
                    }
                }

                if (_lastCounterUpdate != null)
                {
                    frame.Texts.Add(new VcaTextWrapper
                    {
                        Text = $"Counter[{_lastCounterUpdate.CounterId}]: {_lastCounterUpdate.CounterValue}",
                        Position = new VcaPointWrapper { X = 10, Y = 10 },
                        FontSize = 14.0f
                    });
                }

                if (_lastFireAlarm != null && (_lastFireAlarm.FlameAlarm || _lastFireAlarm.SmokeAlarm))
                {
                    string alarmText = _lastFireAlarm.FlameAlarm ? "!! FLAME DETECTED !!" : "!! SMOKE DETECTED !!";
                    frame.Texts.Add(new VcaTextWrapper
                    {
                        Text = alarmText,
                        Position = new VcaPointWrapper { X = 10, Y = (int)(_videoResolution.Height - 30.0f) },
                        FontSize = 24.0f
                    });
                }

                if (_lastCrowdDensity != null)
                {
                    int yOffset = 40;
                    foreach (var area in _lastCrowdDensity.Areas)
                    {
                        if (!area.IsEstimated) continue;
                        frame.Texts.Add(new VcaTextWrapper
                        {
                            Text = $"Crowd Area[{area.AreaIndex}]: {area.DensityPercent}%",
                            Position = new VcaPointWrapper { X = 10, Y = yOffset },
                            FontSize = 14.0f
                        });
                        yOffset += 20;
                    }
                }
            }
            VcaFrameReady?.Invoke(frame);
        }

        private void CleanupStaleObjects(object? state)
        {
            var now = DateTime.UtcNow;
            var staleIds = _liveObjects.Where(kvp => (now - kvp.Value.LastUpdated).TotalSeconds > 5).Select(kvp => kvp.Key).ToList();
            if (staleIds.Any())
            {
                foreach (var id in staleIds)
                {
                    _liveObjects.TryRemove(id, out _);
                }
                ComposeAndRaiseVcaFrame();
            }
        }

        public void Dispose()
        {
            _cleanupTimer?.Dispose();
        }


    }
}