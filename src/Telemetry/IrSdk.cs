using System;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Security.AccessControl;
using System.Text;
using System.Threading;

namespace RelativePlus.Telemetry
{
    /// <summary>
    /// Minimal reader for the iRacing telemetry shared-memory file. Layout mirrors
    /// irsdk_header / irsdk_varHeader / irsdk_varBuf exactly.
    /// </summary>
    internal sealed class IrSdk : IDisposable
    {
        private const string MemMapFileName = "Local\\IRSDKMemMapFileName";
        private const string DataValidEventName = "Local\\IRSDKDataValidEvent";

        // irsdk_header field offsets (ints, 4 bytes each)
        private const int OffStatus = 4;
        private const int OffSessionInfoUpdate = 12;
        private const int OffSessionInfoLen = 16;
        private const int OffSessionInfoOffset = 20;
        private const int OffNumVars = 24;
        private const int OffVarHeaderOffset = 28;
        private const int OffNumBuf = 32;
        private const int OffBufLen = 36;
        private const int OffVarBuf = 48;   // after 12 ints (incl. 2 pad ints)

        private const int VarBufStride = 16;     // tickCount, bufOffset, pad[2]
        private const int VarHeaderStride = 144; // 16 + name32 + desc64 + unit32
        private const int MaxString = 32;
        private const int StatusConnected = 1;

        private MemoryMappedFile _mmf;
        private MemoryMappedViewAccessor _view;
        private EventWaitHandle _dataValidEvent;

        private readonly Dictionary<string, VarHeader> _vars =
            new Dictionary<string, VarHeader>(StringComparer.Ordinal);

        // .NET 8 only knows Windows code pages once the provider is registered.
        private static readonly Encoding Windows1252 = LoadWindows1252();

        private static Encoding LoadWindows1252()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1252);
        }

        private byte[] _buffer = new byte[0];
        private int _lastSessionInfoUpdate = -1;

        public bool IsConnected { get; private set; }
        public string SessionInfoYaml { get; private set; }
        public bool SessionInfoChanged { get; private set; }

        private struct VarHeader
        {
            public int Type;
            public int Offset;
            public int Count;
        }

        public bool Startup()
        {
            if (_view != null) return true;
            try
            {
                _mmf = MemoryMappedFile.OpenExisting(MemMapFileName, MemoryMappedFileRights.Read);
                _view = _mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            }
            catch (Exception)
            {
                Shutdown();
                return false;
            }

            try
            {
                _dataValidEvent = EventWaitHandleAcl.OpenExisting(
                    DataValidEventName, EventWaitHandleRights.Synchronize);
            }
            catch (Exception)
            {
                _dataValidEvent = null;
            }

            return true;
        }

        public void Shutdown()
        {
            if (_view != null) { _view.Dispose(); _view = null; }
            if (_mmf != null) { _mmf.Dispose(); _mmf = null; }
            if (_dataValidEvent != null) { _dataValidEvent.Close(); _dataValidEvent = null; }
            _vars.Clear();
            _lastSessionInfoUpdate = -1;
            IsConnected = false;
        }

        /// <summary>Wait for the sim to signal fresh data, then latch the newest buffer.</summary>
        public bool WaitForData(int timeoutMs)
        {
            if (!Startup()) { IsConnected = false; return false; }
            if (_dataValidEvent != null) _dataValidEvent.WaitOne(timeoutMs);
            else Thread.Sleep(16);
            return Latch();
        }

        /// <summary>Copy the most recently written telemetry line into a local buffer.</summary>
        private bool Latch()
        {
            if (_view == null) return false;

            int status = _view.ReadInt32(OffStatus);
            IsConnected = (status & StatusConnected) != 0;
            if (!IsConnected) { _vars.Clear(); _lastSessionInfoUpdate = -1; return false; }

            int numBuf = _view.ReadInt32(OffNumBuf);
            int bufLen = _view.ReadInt32(OffBufLen);
            if (bufLen <= 0 || numBuf <= 0) return false;

            // Highest tick count wins: that is the freshest complete line.
            int bestTick = int.MinValue, bestOffset = -1, bestIndex = -1;
            for (int i = 0; i < numBuf && i < 4; i++)
            {
                int tick = _view.ReadInt32(OffVarBuf + i * VarBufStride);
                if (tick > bestTick)
                {
                    bestTick = tick;
                    bestOffset = _view.ReadInt32(OffVarBuf + i * VarBufStride + 4);
                    bestIndex = i;
                }
            }
            if (bestOffset < 0) return false;

            if (_buffer.Length != bufLen) _buffer = new byte[bufLen];
            _view.ReadArray(bestOffset, _buffer, 0, bufLen);

            // Re-check the same buffer's own tick after copying; if it moved, the line
            // was torn. Checking the max across all buffers would instead flag a tear
            // whenever a different buffer ticked over mid-copy, leaving the one just
            // read untouched but rejected.
            int tickAfter = _view.ReadInt32(OffVarBuf + bestIndex * VarBufStride);
            if (tickAfter != bestTick) return false;

            if (_vars.Count == 0) LoadVarHeaders();
            LoadSessionInfoIfChanged();
            return true;
        }

        private void LoadVarHeaders()
        {
            int numVars = _view.ReadInt32(OffNumVars);
            int varHeaderOffset = _view.ReadInt32(OffVarHeaderOffset);
            if (numVars <= 0 || numVars > 4096) return;

            var nameBytes = new byte[MaxString];
            for (int i = 0; i < numVars; i++)
            {
                int b = varHeaderOffset + i * VarHeaderStride;
                var vh = new VarHeader
                {
                    Type = _view.ReadInt32(b),
                    Offset = _view.ReadInt32(b + 4),
                    Count = _view.ReadInt32(b + 8)
                };
                _view.ReadArray(b + 16, nameBytes, 0, MaxString);
                int len = Array.IndexOf(nameBytes, (byte)0);
                if (len < 0) len = MaxString;
                if (len == 0) continue;
                _vars[Encoding.ASCII.GetString(nameBytes, 0, len)] = vh;
            }
        }

        private void LoadSessionInfoIfChanged()
        {
            SessionInfoChanged = false;
            int update = _view.ReadInt32(OffSessionInfoUpdate);
            if (update == _lastSessionInfoUpdate) return;

            int len = _view.ReadInt32(OffSessionInfoLen);
            int offset = _view.ReadInt32(OffSessionInfoOffset);
            if (len <= 0 || offset <= 0) return;

            var raw = new byte[len];
            _view.ReadArray(offset, raw, 0, len);
            int end = Array.IndexOf(raw, (byte)0);
            if (end < 0) end = len;

            // The sim writes this block in Windows-1252, not UTF-8; decoding it as UTF-8
            // garbles accented driver names.
            SessionInfoYaml = Windows1252.GetString(raw, 0, end);
            _lastSessionInfoUpdate = update;
            SessionInfoChanged = true;
        }

        private bool TryVar(string name, out VarHeader vh, int index, out int byteOffset)
        {
            byteOffset = 0;
            if (!_vars.TryGetValue(name, out vh)) return false;
            if (index < 0 || index >= vh.Count) return false;
            int size = VarSize(vh.Type);
            byteOffset = vh.Offset + index * size;
            return byteOffset >= 0 && byteOffset + size <= _buffer.Length;
        }

        private static int VarSize(int type)
        {
            switch (type)
            {
                case 0: case 1: return 1;          // char, bool
                case 2: case 3: case 4: return 4;  // int, bitField, float
                case 5: return 8;                  // double
                default: return 0;
            }
        }

        public int GetInt(string name, int index = 0, int fallback = 0)
        {
            VarHeader vh; int o;
            if (!TryVar(name, out vh, index, out o)) return fallback;
            if (vh.Type == 2 || vh.Type == 3) return BitConverter.ToInt32(_buffer, o);
            if (vh.Type == 4) return (int)Math.Round(BitConverter.ToSingle(_buffer, o));
            if (vh.Type == 1 || vh.Type == 0) return _buffer[o];
            return fallback;
        }

        public float GetFloat(string name, int index = 0, float fallback = 0f)
        {
            VarHeader vh; int o;
            if (!TryVar(name, out vh, index, out o)) return fallback;
            if (vh.Type == 4) return BitConverter.ToSingle(_buffer, o);
            if (vh.Type == 5) return (float)BitConverter.ToDouble(_buffer, o);
            if (vh.Type == 2) return BitConverter.ToInt32(_buffer, o);
            return fallback;
        }

        public double GetDouble(string name, int index = 0, double fallback = 0.0)
        {
            VarHeader vh; int o;
            if (!TryVar(name, out vh, index, out o)) return fallback;
            if (vh.Type == 5) return BitConverter.ToDouble(_buffer, o);
            if (vh.Type == 4) return BitConverter.ToSingle(_buffer, o);
            if (vh.Type == 2) return BitConverter.ToInt32(_buffer, o);
            return fallback;
        }

        public bool GetBool(string name, int index = 0, bool fallback = false)
        {
            VarHeader vh; int o;
            if (!TryVar(name, out vh, index, out o)) return fallback;
            if (vh.Type == 1 || vh.Type == 0) return _buffer[o] != 0;
            if (vh.Type == 2 || vh.Type == 3) return BitConverter.ToInt32(_buffer, o) != 0;
            return fallback;
        }

        public bool HasVar(string name) { return _vars.ContainsKey(name); }

        public void Dispose() { Shutdown(); }
    }
}
