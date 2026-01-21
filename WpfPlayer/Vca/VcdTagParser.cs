using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static WpfPlayer.Vca.DataModels;

namespace WpfPlayer.Vca
{

    // --- 步驟 3: 建立靜態封包解析器與 BitReader 輔助類別 ---

    #region Static Tag Parser
    /// <summary>
    /// 一個靜態類別，專門負責解析 VCD 標籤的二進位資料。
    /// 所有方法都是純函數，不依賴外部狀態。
    /// </summary>
    public static class VcdTagParser
    {
        private static readonly Dictionary<uint, string> StandardEventTypeMap = new()
    {
        { 1, "Object in field" }, { 2, "Crossing line" }, { 3, "Loitering" },
        { 5, "Condition change" }, { 6, "Following route" }, { 7, "Tampering" },
        { 8, "Removed object" }, { 9, "Idle object" }, { 10, "Entering field" },
        { 11, "Leaving field" }, { 13, "Similarity search" }, { 14, "Crowd detection" },
        { 15, "Counter" }, { 16, "BEV people counter" }, { 40, "Flow in field" },
        { 41, "Counterflow in field" }
    };

        public static AlarmEvent ParseAlarmEvent(byte[] data, int offset, int length, string cameraName, uint rtpTimestamp)
        {
            if (length < 8) return null;
            try
            {
                int id = ReadUInt16BigEndian(data, offset + 4) & 0x1FFF;
                string eventName = length > 8 ? Encoding.BigEndianUnicode.GetString(data, offset + 8, length - 8).TrimEnd('\0') : "";
                return new AlarmEvent(cameraName, rtpTimestamp, id, eventName, DateTime.UtcNow);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR] 解析通用警報 (0x0032) 失敗: {ex.Message}");
                return null;
            }
        }

        public static StandardEvent1 ParseStandardEvent1(byte[] data, int offset, int length, string cameraName, uint rtpTimestamp)
        {
            if (length != 12) return null;
            try
            {
                uint startTime = ReadUInt32BigEndian(data, offset);
                uint eventId = ReadUInt32BigEndian(data, offset + 4);
                uint objectId = ReadUInt32BigEndian(data, offset + 8);
                uint eventTypeNum = (eventId >> 16) & 0xFFFF;
                uint ruleTaskNum = eventId & 0xFFFF;
                string eventTypeName = StandardEventTypeMap.GetValueOrDefault(eventTypeNum, $"Unknown ({eventTypeNum})");
                return new StandardEvent1(cameraName, rtpTimestamp, eventId, eventTypeName, ruleTaskNum, objectId, DateTime.UtcNow);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR] 解析 VCA 規則事件 (0x0011) 失敗: {ex.Message}");
                return null;
            }
        }

        public static List<CounterUpdate> ParseCounterUpdates(byte[] data, int offset, int length)
        {
            if (length < 1) return null;
            var updates = new List<CounterUpdate>();
            try
            {
                byte numCounter = data[offset++];
                int bytesRemaining = length - 1;
                for (int i = 0; i < numCounter && bytesRemaining >= 5; i++)
                {
                    byte counterId = data[offset++];
                    uint counterValue = ReadUInt32BigEndian(data, offset);
                    offset += 4;
                    bytesRemaining -= 5;
                    updates.Add(new CounterUpdate(counterId, counterValue, DateTime.UtcNow));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR] 解析計數器事件 (0x0026) 失敗: {ex.Message}");
                return null;
            }
            return updates;
        }

        public static ObjectPropertiesData ParseObjectProperties(byte[] data, int offset, int length)
        {
            int startOffset = offset;
            if (length < 5) return null;
            try
            {
                uint objectId = ReadUInt32BigEndian(data, offset);
                if (objectId == 0) return null;
                offset += 4;
                byte flags = data[offset++];
                bool idleFlag = (flags & 0x20) != 0;
                if (idleFlag) { if (offset + 4 > startOffset + length) return null; offset += 4; }

                ObjectShape shape = null;
                ObjectMotion motion = null;
                ObjectClassData classInfo = null; // <--- 1. 初始化變數
                int subTagsEndOffset = startOffset + length;
                while (offset + 2 <= subTagsEndOffset)
                {
                    byte subTagId = data[offset++];
                    int subTagLength = data[offset++] & 0x3F;
                    if (offset + subTagLength > subTagsEndOffset) break;
                    if (subTagId == 0x12) shape = ParseObjectShapePolygon(data, offset, subTagLength);
                    else if (subTagId == 0x00) motion = ParseObjectMotion(data, offset, subTagLength);
                    else if (subTagId == 0x06) classInfo = ParseObjectClass(data, offset, subTagLength);
                    offset += subTagLength;
                }
                return new ObjectPropertiesData(objectId, shape, motion, classInfo);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR] 解析物件屬性 (0x0004) 失敗: {ex.Message}");
                return null;
            }
        }

        public static List<uint> ParseDeletedObjectsList(byte[] data, int offset, int length)
        {
            var deletedIds = new List<uint>();
            int numDeleted = length / 4;
            for (int i = 0; i < numDeleted; i++)
            {
                deletedIds.Add(ReadUInt32BigEndian(data, offset + (i * 4)));
            }
            return deletedIds;
        }

        public static AlarmFlags ParseAlarmFlags(byte[] data, int offset, int length)
        {
            try
            {
                var bitReader = new BitReader(data, offset, length);
                if (bitReader.RemainingBits < 11) return null;
                return new AlarmFlags(
                    bitReader.ReadBits(1) == 1, bitReader.ReadBits(1) == 1, bitReader.ReadBits(1) == 1,
                    bitReader.ReadBits(1) == 1, bitReader.ReadBits(1) == 1, bitReader.ReadBits(1) == 1,
                    bitReader.ReadBits(1) == 1, bitReader.ReadBits(1) == 1, bitReader.ReadBits(1) == 1,
                    bitReader.ReadBits(1) == 1, bitReader.ReadBits(1) == 1, DateTime.UtcNow
                );
            }
            catch (Exception ex) { Console.WriteLine($"[ERROR] 解析全域警報旗標 (0x0002) 失敗: {ex.Message}"); return null; }
        }

        public static MotionMap ParseMotionMap(byte[] data, int offset, int length)
        {
            try
            {
                var bitReader = new BitReader(data, offset, length);
                if (bitReader.RemainingBits < 4) return null;
                bool bitsForCellChanged = bitReader.ReadBits(1) == 1;
                int numNibblesMinus1 = (int)bitReader.ReadBits(3);
                int v = 4 * (numNibblesMinus1 + 1);
                if (bitReader.RemainingBits < v * 6) return null;

                int cellsX = (int)bitReader.ReadBits(v);
                int cellsY = (int)bitReader.ReadBits(v);
                bitReader.ReadBits(v * 4);

                if (bitsForCellChanged) bitReader.AlignToNextByte();

                var cellChanged = new bool[cellsY, cellsX];
                int cellBitSize = bitsForCellChanged ? 8 : 1;
                for (int y = 0; y < cellsY; y++)
                {
                    for (int x = 0; x < cellsX; x++)
                    {
                        if (bitReader.RemainingBits < cellBitSize) break;
                        cellChanged[y, x] = bitReader.ReadBits(cellBitSize) > 0;
                    }
                }
                return new MotionMap(cellsX, cellsY, cellChanged, DateTime.UtcNow);
            }
            catch (Exception ex) { Console.WriteLine($"[ERROR] 解析動態熱圖 (0x0003) 失敗: {ex.Message}"); return null; }
        }

        public static TextDisplayData ParseTextDisplay(byte[] data, int offset, int length)
        {
            try
            {
                if (length < 1) return null;
                int textDataLength = data[offset++];
                if (length < 1 + textDataLength + 4) return null;

                string text = Encoding.Unicode.GetString(data, offset, textDataLength);
                offset += textDataLength;
                int posX = data[offset++];
                int posY = data[offset++];
                int fontSize = data[offset++];
                int duration = data[offset++];
                return new TextDisplayData(text, posX, posY, fontSize, duration, DateTime.UtcNow);
            }
            catch (Exception ex) { Console.WriteLine($"[ERROR] 解析文字顯示 (0x003D) 失敗: {ex.Message}"); return null; }
        }

        public static FacePropertiesData ParseFaceObjectProperties(byte[] data, int offset, int length)
        {
            if (length < 19) return null;
            try
            {
                int startOffset = offset;
                uint faceId = ReadUInt32BigEndian(data, offset);
                bool alarmFlag = (data[offset + 4] & 0x80) != 0;
                bool assignedObjectFlag = (data[offset + 4] & 0x40) != 0;
                offset += 5;

                var ul = new Point((short)ReadUInt16BigEndian(data, offset), (short)ReadUInt16BigEndian(data, offset + 2));
                var lr = new Point((short)ReadUInt16BigEndian(data, offset + 4), (short)ReadUInt16BigEndian(data, offset + 6));
                offset += 8;

                ushort trackedConfidence = ReadUInt16BigEndian(data, offset);
                ushort imageConfidence = ReadUInt16BigEndian(data, offset + 2);
                offset += 6;

                uint assignedObjectId = 0;
                if (assignedObjectFlag && length >= (offset - startOffset) + 4)
                {
                    assignedObjectId = ReadUInt32BigEndian(data, offset);
                }
                return new FacePropertiesData(faceId, alarmFlag, ul, lr, trackedConfidence, imageConfidence, assignedObjectId);
            }
            catch (Exception ex) { Console.WriteLine($"[ERROR] 解析臉部物件屬性 (0x003E) 失敗: {ex.Message}"); return null; }
        }

        public static List<uint> ParseDeletedFaceObjectsList(byte[] data, int offset, int length)
        {
            return ParseDeletedObjectsList(data, offset, length);
        }

        public static CrowdDensityInfo ParseCrowdDensity(byte[] data, int offset, int length)
        {
            try
            {
                var bitReader = new BitReader(data, offset, length);
                int numAreas = (int)bitReader.ReadBits(8);
                var areas = new List<CrowdAreaDensity>();
                for (int i = 0; i < numAreas; i++)
                {
                    if (bitReader.RemainingBits < 1) break;
                    bool isEstimated = bitReader.ReadBits(1) == 1;
                    int density = 0;
                    if (isEstimated)
                    {
                        if (bitReader.RemainingBits < 7) break;
                        density = (int)bitReader.ReadBits(7);
                    }
                    areas.Add(new CrowdAreaDensity(i, isEstimated, density));
                }
                return new CrowdDensityInfo(areas, DateTime.UtcNow);
            }
            catch (Exception ex) { Console.WriteLine($"[ERROR] 解析人群密度 (0x0038) 失敗: {ex.Message}"); return null; }
        }

        private static List<FireDetectionArea> ParseFireDetectionAreas(byte[] data, int offset, int length)
        {
            if (length < 1) return new List<FireDetectionArea>();
            int numAreas = data[offset++];
            var areas = new List<FireDetectionArea>();
            int currentOffset = offset;
            for (int i = 0; i < numAreas; i++)
            {
                if (currentOffset + 8 > offset + length) break;
                int x = ReadUInt16BigEndian(data, currentOffset);
                int y = ReadUInt16BigEndian(data, currentOffset + 2);
                int w = ReadUInt16BigEndian(data, currentOffset + 4);
                int h = ReadUInt16BigEndian(data, currentOffset + 6);
                areas.Add(new FireDetectionArea(x, y, w, h));
                currentOffset += 8;
            }
            return areas;
        }

        public static FlameDetectionInfo ParseFlameDetection(byte[] data, int offset, int length)
        {
            try
            {
                return new FlameDetectionInfo(ParseFireDetectionAreas(data, offset, length), DateTime.UtcNow);
            }
            catch (Exception ex) { Console.WriteLine($"[ERROR] 解析火焰偵測 (0x0049) 失敗: {ex.Message}"); return null; }
        }

        public static SmokeDetectionInfo ParseSmokeDetection(byte[] data, int offset, int length)
        {
            try
            {
                return new SmokeDetectionInfo(ParseFireDetectionAreas(data, offset, length), DateTime.UtcNow);
            }
            catch (Exception ex) { Console.WriteLine($"[ERROR] 解析煙霧偵測 (0x004A) 失敗: {ex.Message}"); return null; }
        }

        public static FireAlarmFlags ParseFireAlarm(byte[] data, int offset, int length)
        {
            try
            {
                var bitReader = new BitReader(data, offset, length);
                if (bitReader.RemainingBits < 4) return null;
                return new FireAlarmFlags(
                    bitReader.ReadBits(1) == 1, bitReader.ReadBits(1) == 1,
                    bitReader.ReadBits(1) == 1, bitReader.ReadBits(1) == 1,
                    DateTime.UtcNow
                );
            }
            catch (Exception ex) { Console.WriteLine($"[ERROR] 解析火警旗標 (0x004C) 失敗: {ex.Message}"); return null; }
        }

        private static ObjectShape ParseObjectShapePolygon(byte[] data, int offset, int length)
        {
            if (length < 1) return null;
            try
            {
                var bitReader = new BitReader(data, offset, length);
                int numNibblesPosMinus1 = (int)bitReader.ReadBits(2);
                int numNibblesDimMinus1 = (int)bitReader.ReadBits(2);
                int v = 4 * (numNibblesPosMinus1 + 1);
                int w = 4 * (numNibblesDimMinus1 + 1);
                if (bitReader.RemainingBits < 2 * v + 6 * w) return null;

                int x_pos = bitReader.ReadBitsSigned(v);
                int y_pos = bitReader.ReadBitsSigned(v);
                uint width_minus1 = bitReader.ReadBits(w);
                uint height_minus1 = bitReader.ReadBits(w);
                bitReader.ReadBits(w * 2);
                bitReader.ReadBits(v * 2);
                int x_start_rel = (int)bitReader.ReadBits(w);
                int y_start_rel = (int)bitReader.ReadBits(w);
                if (bitReader.RemainingBits >= 2 * w) { bitReader.ReadBits(2 * w); }

                var polygon = new List<Point>();
                if (bitReader.RemainingBits >= 16)
                {
                    int num_vertices_minus1 = (int)bitReader.ReadBits(16);
                    if (num_vertices_minus1 > 0 && bitReader.RemainingBits >= 4)
                    {
                        int num_bits_delta_pos = (int)bitReader.ReadBits(4) + 1;
                        int lastX = x_pos + x_start_rel;
                        int lastY = y_pos + y_start_rel;
                        polygon.Add(new Point(lastX, lastY));

                        for (int i = 0; i < num_vertices_minus1; i++)
                        {
                            if (bitReader.RemainingBits < 2 * num_bits_delta_pos) break;
                            int delta_x = bitReader.ReadBitsSigned(num_bits_delta_pos);
                            int delta_y = bitReader.ReadBitsSigned(num_bits_delta_pos);
                            int currentX = lastX + delta_x;
                            int currentY = lastY + delta_y;
                            polygon.Add(new Point(currentX, currentY));
                            lastX = currentX;
                            lastY = currentY;
                        }
                    }
                }
                return new ObjectShape(new Point(x_pos, y_pos), (int)width_minus1 + 1, (int)height_minus1 + 1, polygon);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR] 解析物件形狀多邊形 (0x12) 失敗: {ex.Message}");
                return null;
            }
        }

        private static ObjectMotion ParseObjectMotion(byte[] data, int offset, int length)
        {
            if (length < 6) return null;
            try
            {
                short motion_vector_x_raw = (short)ReadUInt16BigEndian(data, offset);
                short motion_vector_y_raw = (short)ReadUInt16BigEndian(data, offset + 2);
                return new ObjectMotion(motion_vector_x_raw / 16.0f, motion_vector_y_raw / 16.0f);
            }
            catch { return null; }
        }

        // 【新增】解析 Object Class (Tag 0x06)
        private static ObjectClassData ParseObjectClass(byte[] data, int offset, int length)
        {
            // 根據 Table 20: Syntax of object class，長度應為 2 bytes
            if (length < 2) return null;
            try
            {
                int certainty = data[offset];      // byte 1: certainty
                int classValue = data[offset + 1]; // byte 2: class id

                // 將數值轉換為我們定義的 Enum
                var classType = Enum.IsDefined(typeof(VcaObjectClass), classValue)
                    ? (VcaObjectClass)classValue
                    : VcaObjectClass.Unknown;

                return new ObjectClassData(certainty, classType);
            }
            catch
            {
                return null;
            }
        }

        public static FrameInfoData ParseFrameInfo(byte[] data, int offset, int length)
        {
            // 根據 Table 7: Syntax of frame info
            if (length < 6) return null;
            try
            {
                // 跳過 frame_skip (16 bits)
                int width = ReadUInt16BigEndian(data, offset + 2);
                int height = ReadUInt16BigEndian(data, offset + 4);
                return new FrameInfoData(width, height, DateTime.UtcNow);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR] 解析 FrameInfo (0x0001) 失敗: {ex.Message}");
                return null;
            }
        }

        public static ushort ReadUInt16BigEndian(byte[] data, int offset) => (ushort)((data[offset] << 8) | data[offset + 1]);
        public static uint ReadUInt32BigEndian(byte[] data, int offset) => (uint)((data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3]);
    }
    #endregion

    #region BitReader Helper Class
    /// <summary>
    /// BitReader 輔助類別，用於從位元組陣列中讀取指定長度的位元
    /// </summary>
    public class BitReader
    {
        private readonly byte[] _data;
        private readonly int _endBitPosition;
        private int _currentBitPosition;
        public int RemainingBits => _endBitPosition - _currentBitPosition;
        public BitReader(byte[] data, int byteOffset, int byteLength)
        {
            _data = data;
            _currentBitPosition = byteOffset * 8;
            _endBitPosition = (byteOffset + byteLength) * 8;
        }
        public void AlignToNextByte()
        {
            int remainder = _currentBitPosition % 8;
            if (remainder != 0) _currentBitPosition += (8 - remainder);
        }
        public uint ReadBits(int numBits)
        {
            if (numBits <= 0 || numBits > 32) throw new ArgumentOutOfRangeException(nameof(numBits), "讀取的位元數必須在 1 到 32 之間。");
            if (_currentBitPosition + numBits > _endBitPosition) throw new EndOfStreamException("試圖讀取超過緩衝區結尾的位元。");
            uint value = 0;
            for (int i = 0; i < numBits; i++)
            {
                int byteIndex = _currentBitPosition / 8;
                int bitInByteIndex = 7 - (_currentBitPosition % 8);
                if (((_data[byteIndex] >> bitInByteIndex) & 1) == 1)
                {
                    value |= (uint)(1 << (numBits - 1 - i));
                }
                _currentBitPosition++;
            }
            return value;
        }
        public int ReadBitsSigned(int numBits)
        {
            uint rawValue = ReadBits(numBits);
            if ((rawValue & (1 << (numBits - 1))) != 0)
            {
                uint mask = (uint.MaxValue << numBits);
                return (int)(rawValue | mask);
            }
            return (int)rawValue;
        }
    }
    #endregion

}
