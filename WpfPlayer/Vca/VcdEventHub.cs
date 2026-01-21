using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static WpfPlayer.Vca.DataModels;

namespace WpfPlayer.Vca
{

    // --- 步驟 2: 建立新的事件中心 ---

    #region VCD Event Hub
    /// <summary>
    /// 事件中心 (Event Hub)，作為事件的生產者和消費者之間的中介。
    /// 它定義了一系列強型別的事件，供系統其他部分訂閱和發布。
    /// </summary>
    public class VcdEventHub
    {
        public event Action<string, AlarmEvent> AlarmEventParsed;
        public event Action<string, StandardEvent1> StandardEvent1Parsed;
        public event Action<string, CounterUpdate> CounterUpdateParsed;
        public event Action<string, TrackedObject> ObjectUpdated;
        public event Action<string, uint> ObjectRemoved;
        public event Action<string, TrackedFaceObject> FaceUpdated;
        public event Action<string, uint> FaceRemoved;
        public event Action<string, AlarmFlags> AlarmFlagsParsed;
        public event Action<string, MotionMap> MotionMapParsed;
        public event Action<string, TextDisplayData> TextDisplayParsed;
        public event Action<string, CrowdDensityInfo> CrowdDensityParsed;
        public event Action<string, FlameDetectionInfo> FlameDetectionParsed;
        public event Action<string, SmokeDetectionInfo> SmokeDetectionParsed;
        public event Action<string, FireAlarmFlags> FireAlarmParsed;
        public event Action<string, FrameInfoData> FrameInfoParsed;

        public void RaiseAlarmEvent(string camera, AlarmEvent data) => AlarmEventParsed?.Invoke(camera, data);
        public void RaiseStandardEvent1(string camera, StandardEvent1 data) => StandardEvent1Parsed?.Invoke(camera, data);
        public void RaiseCounterUpdate(string camera, CounterUpdate data) => CounterUpdateParsed?.Invoke(camera, data);
        public void RaiseObjectUpdated(string camera, TrackedObject data) => ObjectUpdated?.Invoke(camera, data);
        public void RaiseObjectRemoved(string camera, uint objectId) => ObjectRemoved?.Invoke(camera, objectId);
        public void RaiseFaceUpdated(string camera, TrackedFaceObject data) => FaceUpdated?.Invoke(camera, data);
        public void RaiseFaceRemoved(string camera, uint faceId) => FaceRemoved?.Invoke(camera, faceId);
        public void RaiseAlarmFlags(string camera, AlarmFlags data) => AlarmFlagsParsed?.Invoke(camera, data);
        public void RaiseMotionMap(string camera, MotionMap data) => MotionMapParsed?.Invoke(camera, data);
        public void RaiseTextDisplay(string camera, TextDisplayData data) => TextDisplayParsed?.Invoke(camera, data);
        public void RaiseCrowdDensity(string camera, CrowdDensityInfo data) => CrowdDensityParsed?.Invoke(camera, data);
        public void RaiseFlameDetection(string camera, FlameDetectionInfo data) => FlameDetectionParsed?.Invoke(camera, data);
        public void RaiseSmokeDetection(string camera, SmokeDetectionInfo data) => SmokeDetectionParsed?.Invoke(camera, data);
        public void RaiseFireAlarm(string camera, FireAlarmFlags data) => FireAlarmParsed?.Invoke(camera, data);
        public void RaiseFrameInfo(string camera, FrameInfoData data) => FrameInfoParsed?.Invoke(camera, data);
    }
    #endregion
}
