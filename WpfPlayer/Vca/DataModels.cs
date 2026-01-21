
namespace WpfPlayer.Vca
{
    public class DataModels
    {

        // --- 步驟 1: 定義所有事件與物件的資料模型 ---

        #region Data Models

        /// <summary>
        /// 代表一個 'alarm_event_tag' (0x0032) 的通用警報事件
        /// </summary>
        public record AlarmEvent(string Camera, uint RtpTimestamp, int AlarmId, string EventName, DateTime ParsedAt);

        /// <summary>
        /// 代表一個 'std_event1_tag' (0x0011) 的標準化 VCA 規則事件
        /// </summary>
        public record StandardEvent1(string Camera, uint RtpTimestamp, uint EventId, string StandardEventType, uint RuleTaskNumber, uint ObjectId, DateTime ParsedAt);

        /// <summary>
        /// 代表單一計數器的更新狀態
        /// </summary>
        public record CounterUpdate(byte CounterId, uint CounterValue, DateTime ParsedAt);

        /// <summary>
        /// 代表一個二維座標點
        /// </summary>
        public record Point(int X, int Y);

        /// <summary>
        /// 代表物體的形狀與位置資訊 (對應 Table 31)
        /// </summary>
        public record ObjectShape(Point BoundingBoxPosition, int Width, int Height, List<Point> Polygon);

        /// <summary>
        /// 代表物體的運動向量 (對應 Table 14)
        /// </summary>
        public record ObjectMotion(float VectorX, float VectorY);

        // 【新增】定義物體種類 (對應 Table 21: Object classification)
        public enum VcaObjectClass
        {
            Unknown = 0,
            Person = 1,
            Head = 2,
            Car = 3,
            GroupOfPersons = 4,
            Bike = 5,
            Truck = 6,
            SmallObject = 7,
            Face = 8
        }

        // 【新增】代表物體分類的資料 (對應 Table 20)
        // Certainty: 0-255 (255 = maximal certainty)
        public record ObjectClassData(int Certainty, VcaObjectClass ClassType);

        /// <summary>
        /// 代表從 object_properties_tag 解析出來的完整資料包
        /// </summary>
        public record ObjectPropertiesData(uint ObjectId, ObjectShape Shape, ObjectMotion Motion, ObjectClassData ClassInfo);

        /// <summary>
        /// 代表一個被追蹤的物件，包含其所有狀態 (應用程式內部使用)
        /// </summary>
        public class TrackedObject
        {
            public uint Id { get; init; }
            public ObjectShape CurrentShape { get; set; }
            public ObjectMotion CurrentMotion { get; set; }
            public ObjectClassData ClassInfo { get; set; }
            public List<Point> Trail { get; } = new List<Point>();
            public DateTime LastUpdated { get; set; }

            public override string ToString()
            {
                string classStr = ClassInfo != null ? $"[{ClassInfo.ClassType} {ClassInfo.Certainty}]" : "";
                if (CurrentShape == null) return $"物件 ID: {Id} {classStr} (無形狀資料)";
                return $"物件 ID: {Id} {classStr}, Pos:({CurrentShape.BoundingBoxPosition.X}, ...";
            }
        }

        /// <summary>
        /// alarm_flags_tag (0x0002) 的資料模型
        /// </summary>
        public record AlarmFlags(
            bool Motion, bool GlobalChange, bool SignalTooBright, bool SignalTooDark,
            bool SignalTooNoisy, bool ImageTooBlurry, bool SignalLoss,
            bool ReferenceImageCheckFailed, bool InvalidConfiguration, bool Flame, bool Smoke,
            DateTime ParsedAt
        );

        /// <summary>
        /// motion_map_tag (0x0003) 的資料模型
        /// </summary>
        public record MotionMap(int CellsX, int CellsY, bool[,] CellChanged, DateTime ParsedAt);

        /// <summary>
        /// text_display_tag (0x003D) 的資料模型
        /// </summary>
        public record TextDisplayData(string Text, int PosX, int PosY, int FontSize, int Duration, DateTime ParsedAt);

        /// <summary>
        /// face_object_properties_tag (0x003E) 的資料模型
        /// </summary>
        public record FacePropertiesData(uint FaceObjectId, bool AlarmFlag, Point UpperLeft, Point LowerRight, ushort TrackedConfidence, ushort ImageConfidence, uint AssignedObjectId);
        public class TrackedFaceObject
        {
            public uint Id { get; init; }
            public FacePropertiesData Properties { get; set; }
            public DateTime LastUpdated { get; set; }
        }

        /// <summary>
        /// crowd_density_tag (0x0038) 的資料模型
        /// </summary>
        public record CrowdAreaDensity(int AreaIndex, bool IsEstimated, int DensityPercent);
        public record CrowdDensityInfo(List<CrowdAreaDensity> Areas, DateTime ParsedAt);

        /// <summary>
        /// flame/smoke detection 的通用資料模型
        /// </summary>
        public record FireDetectionArea(int X, int Y, int Width, int Height);
        public record FlameDetectionInfo(List<FireDetectionArea> AlarmAreas, DateTime ParsedAt);
        public record SmokeDetectionInfo(List<FireDetectionArea> AlarmAreas, DateTime ParsedAt);

        /// <summary>
        /// fire_alarm_tag (0x004C) 的資料模型
        /// </summary>
        public record FireAlarmFlags(
            bool FlameAlarm, bool SmokeAlarm, bool TroubleIlluminationOutOfRange, bool GeneralFireTrouble,
            DateTime ParsedAt
        );

        /// <summary>
        /// frame寬高
        /// </summary>
        /// <param name="Width"></param>
        /// <param name="Height"></param>
        /// <param name="ParsedAt"></param>
        public record FrameInfoData(int Width, int Height, DateTime ParsedAt);

        #endregion
    }

}
