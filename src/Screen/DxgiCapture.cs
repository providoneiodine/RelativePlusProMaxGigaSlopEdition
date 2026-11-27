using System;
using System.Collections.Generic;
using System.Drawing;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace RelativePlus.Screen
{
    /// <summary>
    /// DXGI desktop duplication: the latest desktop image is kept on the GPU per monitor,
    /// and a grab copies only the requested rectangle back. That costs well under a
    /// millisecond, where BitBlt waits for the next composed frame.
    /// </summary>
    internal sealed class DxgiCapture : IFastCapture
    {
        private sealed class Output
        {
            public Rectangle Bounds;
            public ID3D11Device Device;
            public ID3D11DeviceContext Context;
            public IDXGIOutputDuplication Dup;
            public ID3D11Texture2D Shadow;   // last desktop image, on the GPU
            public ID3D11Texture2D Staging;  // CPU-readable, sized to the last request
            public int StagingW, StagingH;
            public bool HaveImage;

            public void Dispose()
            {
                if (Staging != null) Staging.Dispose();
                if (Shadow != null) Shadow.Dispose();
                if (Dup != null) Dup.Dispose();
                if (Context != null) Context.Dispose();
                if (Device != null) Device.Dispose();
            }
        }

        private readonly object _lock = new object();
        private List<Output> _outputs;
        private DateTime _retryAt;

        /// <summary>Why the last open or grab failed, for diagnostics.</summary>
        public static string LastError = "";

        /// <summary>Null when duplication is unavailable, e.g. over Remote Desktop.</summary>
        public static DxgiCapture Create()
        {
            var c = new DxgiCapture();
            lock (c._lock) { c.Open(); return c._outputs != null && c._outputs.Count > 0 ? c : null; }
        }

        public void Reset()
        {
            lock (_lock) { Close(); _retryAt = DateTime.MinValue; }
        }

        public void Dispose()
        {
            lock (_lock) Close();
        }

        public bool TryGrab(int x, int y, int w, int h, int[] dst)
        {
            lock (_lock)
            {
                if (_outputs == null)
                {
                    if (DateTime.UtcNow < _retryAt) return false;
                    Open();
                    if (_outputs == null) return false;
                }
                var want = new Rectangle(x, y, w, h);
                // A grab that spans monitors is filled piece by piece.
                var covered = 0L;
                foreach (var o in _outputs)
                {
                    var part = Rectangle.Intersect(want, o.Bounds);
                    if (part.Width <= 0 || part.Height <= 0) continue;
                    if (!Copy(o, part, want, dst)) { Close(); _retryAt = DateTime.UtcNow.AddSeconds(1); return false; }
                    covered += (long)part.Width * part.Height;
                }
                // Off every monitor: let GDI fill it the way it always has.
                return covered == (long)w * h;
            }
        }

        private void Open()
        {
            Close();
            var list = new List<Output>();
            try
            {
                using (var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>())
                {
                    for (uint a = 0; factory.EnumAdapters1(a, out IDXGIAdapter1 adapter).Success; a++)
                        using (adapter)
                            for (uint i = 0; adapter.EnumOutputs(i, out IDXGIOutput output).Success; i++)
                                using (output)
                                {
                                    var o = OpenOutput(adapter, output);
                                    if (o != null) list.Add(o);
                                }
                }
            }
            catch (Exception e) { LastError = "enumerate: " + e.Message; }
            if (list.Count == 0) { _outputs = null; _retryAt = DateTime.UtcNow.AddSeconds(5); return; }
            _outputs = list;
        }

        private static Output OpenOutput(IDXGIAdapter1 adapter, IDXGIOutput output)
        {
            var desc = output.Description;
            // Rotated monitors hand back an unrotated image; GDI handles those correctly.
            if (!desc.AttachedToDesktop || desc.Rotation != ModeRotation.Identity)
            {
                LastError = desc.DeviceName + ": skipped (detached or rotated)";
                return null;
            }
            var o = new Output();
            try
            {
                var levels = new[] { FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0 };
                D3D11.D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport, levels,
                                        out o.Device, out o.Context).CheckError();
                var r = desc.DesktopCoordinates;
                o.Bounds = new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);

                // HDR desktops are FP16; asking for BGRA8 has DXGI convert them for us. That
                // call needs per-monitor DPI awareness, so the plain one is the fallback.
                using (var o5 = output.QueryInterfaceOrNull<IDXGIOutput5>())
                    if (o5 != null)
                        try { o.Dup = o5.DuplicateOutput1(o.Device, new[] { Format.B8G8R8A8_UNorm }); }
                        catch (Exception e) { LastError = "DuplicateOutput1: " + e.Message; }
                if (o.Dup == null)
                    using (var o1 = output.QueryInterface<IDXGIOutput1>()) o.Dup = o1.DuplicateOutput(o.Device);
                o.Shadow = o.Device.CreateTexture2D(new Texture2DDescription
                {
                    Width = (uint)o.Bounds.Width, Height = (uint)o.Bounds.Height, MipLevels = 1, ArraySize = 1,
                    Format = Format.B8G8R8A8_UNorm, SampleDescription = new SampleDescription(1, 0),
                    Usage = ResourceUsage.Default, BindFlags = BindFlags.None, CPUAccessFlags = CpuAccessFlags.None
                });
                return o;
            }
            catch (Exception e) { LastError = desc.DeviceName + ": " + e.Message; o.Dispose(); return null; }
        }

        /// <summary>Pulls any new desktop frame into the shadow, then reads back one piece.</summary>
        private static bool Copy(Output o, Rectangle part, Rectangle want, int[] dst)
        {
            var res = o.Dup.AcquireNextFrame(o.HaveImage ? 0u : 100u, out OutduplFrameInfo info, out IDXGIResource frame);
            if (res.Success)
            {
                try
                {
                    // A zero present time means only the pointer moved; the image is unchanged.
                    if (!o.HaveImage || info.LastPresentTime != 0)
                        using (var tex = frame.QueryInterface<ID3D11Texture2D>())
                            o.Context.CopyResource(o.Shadow, tex);
                    o.HaveImage = true;
                }
                finally { frame.Dispose(); o.Dup.ReleaseFrame(); }
            }
            else if (res.Code != Vortice.DXGI.ResultCode.WaitTimeout.Code) return false;  // access lost, mode change
            if (!o.HaveImage) return false;

            if (o.Staging == null || o.StagingW < part.Width || o.StagingH < part.Height)
            {
                if (o.Staging != null) o.Staging.Dispose();
                o.StagingW = Math.Max(part.Width, o.StagingW);
                o.StagingH = Math.Max(part.Height, o.StagingH);
                o.Staging = o.Device.CreateTexture2D(new Texture2DDescription
                {
                    Width = (uint)o.StagingW, Height = (uint)o.StagingH, MipLevels = 1, ArraySize = 1,
                    Format = Format.B8G8R8A8_UNorm, SampleDescription = new SampleDescription(1, 0),
                    Usage = ResourceUsage.Staging, BindFlags = BindFlags.None, CPUAccessFlags = CpuAccessFlags.Read
                });
            }

            int sx = part.X - o.Bounds.X, sy = part.Y - o.Bounds.Y;
            o.Context.CopySubresourceRegion(o.Staging, 0, 0, 0, 0, o.Shadow, 0,
                                            new Box(sx, sy, 0, sx + part.Width, sy + part.Height, 1));
            var map = o.Context.Map(o.Staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            try
            {
                unsafe
                {
                    byte* src = (byte*)map.DataPointer;
                    int dx = part.X - want.X, dy = part.Y - want.Y;
                    for (int yy = 0; yy < part.Height; yy++)
                    {
                        int* row = (int*)(src + yy * map.RowPitch);
                        int o2 = (dy + yy) * want.Width + dx;
                        for (int xx = 0; xx < part.Width; xx++) dst[o2 + xx] = row[xx] & 0xFFFFFF;
                    }
                }
            }
            finally { o.Context.Unmap(o.Staging, 0); }
            return true;
        }

        private void Close()
        {
            if (_outputs != null) foreach (var o in _outputs) o.Dispose();
            _outputs = null;
        }
    }
}
