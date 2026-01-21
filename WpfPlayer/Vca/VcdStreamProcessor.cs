using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static WpfPlayer.Vca.DataModels;

namespace WpfPlayer.Vca
{

    #region VCD Stream Processor
    /// <summary>
    /// 處理 VCD 位元組串流的核心引擎。
    /// </summary>
    public class VcdStreamProcessor
    {
        private readonly string _cameraName;
        private readonly VcdEventHub _eventHub;
        private readonly Dictionary<uint, TrackedObject> _trackedObjects = new();
        private readonly Dictionary<uint, TrackedFaceObject> _trackedFaces = new();
        private uint _lastKnownRtpTimestamp = 0;

        public VcdStreamProcessor(string cameraName, VcdEventHub eventHub)
        {
            _cameraName = cameraName;
            _eventHub = eventHub ?? throw new ArgumentNullException(nameof(eventHub));
        }

        public void ProcessBuffer(List<byte> buffer)
        {
            while (buffer.Count >= 4)
            {
                uint tagHeader = VcdTagParser.ReadUInt32BigEndian(buffer.ToArray(), 0);
                ushort tagLength = (ushort)(tagHeader & 0x0FFF);
                int totalPacketLength = 4 + tagLength;
                if (buffer.Count < totalPacketLength) break;
                byte[] packetData = buffer.Take(totalPacketLength).ToArray();
                ProcessSingleVcdPacket(packetData);
                buffer.RemoveRange(0, totalPacketLength);
            }
        }

        private void ProcessSingleVcdPacket(byte[] packetData)
        {
            uint tagHeader = VcdTagParser.ReadUInt32BigEndian(packetData, 0);
            ushort tag = (ushort)((tagHeader >> 16) & 0x3FFF);
            ushort tagLength = (ushort)(tagHeader & 0x0FFF);
            int payloadOffset = 4;

            if (tag == 0x0032)
            {
                var evt = VcdTagParser.ParseAlarmEvent(packetData, payloadOffset, tagLength, _cameraName, _lastKnownRtpTimestamp);
                _eventHub.RaiseAlarmEvent(_cameraName, evt);
            }
            else if (tag == 0x0011)
            {
                var evt = VcdTagParser.ParseStandardEvent1(packetData, payloadOffset, tagLength, _cameraName, _lastKnownRtpTimestamp);
                if (evt != null) { _lastKnownRtpTimestamp = evt.RtpTimestamp; _eventHub.RaiseStandardEvent1(_cameraName, evt); }
            }
            else if (tag == 0x0026)
            {
                var updates = VcdTagParser.ParseCounterUpdates(packetData, payloadOffset, tagLength);
                updates?.ForEach(update => _eventHub.RaiseCounterUpdate(_cameraName, update));
            }
            else if (tag == 0x0004)
            {
                var parsedData = VcdTagParser.ParseObjectProperties(packetData, payloadOffset, tagLength);
                if (parsedData != null) HandleObjectPropertiesUpdate(parsedData);
            }
            else if (tag == 0x003F)
            {
                var deletedIds = VcdTagParser.ParseDeletedObjectsList(packetData, payloadOffset, tagLength);
                if (deletedIds != null) deletedIds.ForEach(id => HandleObjectDeletion(id));
            }
            else if (tag == 0x0002)
            {
                var flags = VcdTagParser.ParseAlarmFlags(packetData, payloadOffset, tagLength);
                if (flags != null) _eventHub.RaiseAlarmFlags(_cameraName, flags);
            }
            else if (tag == 0x0003)
            {
                var map = VcdTagParser.ParseMotionMap(packetData, payloadOffset, tagLength);
                if (map != null) _eventHub.RaiseMotionMap(_cameraName, map);
            }
            else if (tag == 0x003D)
            {
                var text = VcdTagParser.ParseTextDisplay(packetData, payloadOffset, tagLength);
                if (text != null) _eventHub.RaiseTextDisplay(_cameraName, text);
            }
            else if (tag == 0x003E)
            {
                var faceData = VcdTagParser.ParseFaceObjectProperties(packetData, payloadOffset, tagLength);
                if (faceData != null) HandleFacePropertiesUpdate(faceData);
            }
            else if (tag == 0x0040)
            {
                var ids = VcdTagParser.ParseDeletedFaceObjectsList(packetData, payloadOffset, tagLength);
                if (ids != null) ids.ForEach(id => HandleFaceDeletion(id));
            }
            else if (tag == 0x0038)
            {
                var info = VcdTagParser.ParseCrowdDensity(packetData, payloadOffset, tagLength);
                if (info != null) _eventHub.RaiseCrowdDensity(_cameraName, info);
            }
            else if (tag == 0x0049)
            {
                var info = VcdTagParser.ParseFlameDetection(packetData, payloadOffset, tagLength);
                if (info != null) _eventHub.RaiseFlameDetection(_cameraName, info);
            }
            else if (tag == 0x004A)
            {
                var info = VcdTagParser.ParseSmokeDetection(packetData, payloadOffset, tagLength);
                if (info != null) _eventHub.RaiseSmokeDetection(_cameraName, info);
            }
            else if (tag == 0x004C)
            {
                var flags = VcdTagParser.ParseFireAlarm(packetData, payloadOffset, tagLength);
                if (flags != null) _eventHub.RaiseFireAlarm(_cameraName, flags);
            }
            else if (tag == 0x0001) // frame_info_tag
            {
                var frameInfo = VcdTagParser.ParseFrameInfo(packetData, payloadOffset, tagLength);
                if (frameInfo != null)
                {
                    // 廣播 FrameInfo 事件
                    _eventHub.RaiseFrameInfo(_cameraName, frameInfo);
                }
            }
        }

        private void HandleObjectPropertiesUpdate(ObjectPropertiesData parsedData)
        {
            if (!_trackedObjects.ContainsKey(parsedData.ObjectId)) _trackedObjects[parsedData.ObjectId] = new TrackedObject { Id = parsedData.ObjectId };
            var trackedObject = _trackedObjects[parsedData.ObjectId];
            trackedObject.LastUpdated = DateTime.UtcNow;
            if (parsedData.Shape != null)
            {
                trackedObject.CurrentShape = parsedData.Shape;
                var centerPoint = new Point(parsedData.Shape.BoundingBoxPosition.X + parsedData.Shape.Width / 2,
                    parsedData.Shape.BoundingBoxPosition.Y + parsedData.Shape.Height );
                trackedObject.Trail.Add(centerPoint);
            }
            // 【修改 2】限制軌跡點數量 (最多保留 20 個)
            while (trackedObject.Trail.Count > 20)
            {
                trackedObject.Trail.RemoveAt(0); // 移除最舊的點
            }
            if (parsedData.Motion != null) trackedObject.CurrentMotion = parsedData.Motion;
            // 【新增】更新分類資訊
            if (parsedData.ClassInfo != null)
            {
                trackedObject.ClassInfo = parsedData.ClassInfo;
            }
            _eventHub.RaiseObjectUpdated(_cameraName, trackedObject);
        }

        private void HandleObjectDeletion(uint objectId)
        {
            if (_trackedObjects.Remove(objectId)) _eventHub.RaiseObjectRemoved(_cameraName, objectId);
        }

        private void HandleFacePropertiesUpdate(FacePropertiesData faceData)
        {
            if (!_trackedFaces.ContainsKey(faceData.FaceObjectId)) _trackedFaces[faceData.FaceObjectId] = new TrackedFaceObject { Id = faceData.FaceObjectId };
            var trackedFace = _trackedFaces[faceData.FaceObjectId];
            trackedFace.Properties = faceData;
            trackedFace.LastUpdated = DateTime.UtcNow;
            _eventHub.RaiseFaceUpdated(_cameraName, trackedFace);
        }

        private void HandleFaceDeletion(uint faceId)
        {
            if (_trackedFaces.Remove(faceId)) _eventHub.RaiseFaceRemoved(_cameraName, faceId);
        }


    }
    #endregion

}
