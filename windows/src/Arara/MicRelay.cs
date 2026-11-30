using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Arara.App;

/// Spec 019: my microphone passed into the cable, so the meeting app keeps CABLE Output as its mic
/// for the whole call whatever the mic is. Through Windows' echo cancellation (EchoMic) at 48 kHz.
/// While `Open` is false (CableRoute.Open: from the press until its voice has played) nothing is
/// written, and the cable carries only the translated voice that DeviceSpeaker plays beside it.
sealed class MicRelay
{
    const int Rate = 48000;
    // Up to 60 ms waiting in the cable. More is the mic's clock running ahead of the cable's: those
    // packets are dropped so the voice never falls behind the face on the video.
    const int MaxQueued = Rate * 60 / 1000;

    readonly EchoMic mic;
    readonly MicWatch watch = new();
    readonly ConcurrentQueue<short[]> packets = new();
    Thread? thread;
    volatile bool running;
    volatile string? error;

    public string MicId { get; }
    public string CableId { get; }
    /// The mic goes through now.
    public volatile bool Open = true;
    /// Why the mic isn't passing (in Portuguese, for the Conexões and the call's line), or null.
    public string? Error => error ?? (mic.Error is not null ? "o microfone parou de responder" : Quiet ? "o microfone não manda som" : null);
    /// Spec 021: open with no error, but no packet for 3 s (MicWatch). It stays open and passes
    /// again when packets come back; a mic unplugged fails (mic.Error) and is opened again.
    public bool Quiet => running && error is null && mic.Error is null && watch.Dead;
    public bool EchoCancelled => mic.EchoCancelled;
    public string Detail => mic.Detail;

    public MicRelay(string micId, string cableId, string? reference)
    {
        MicId = micId; CableId = cableId;
        mic = new EchoMic(micId, reference, Rate, p => { watch.Packet(); if (Open) packets.Enqueue(p); });
    }

    public void Start()
    {
        mic.Start();
        if (mic.Error is { } e) { error = e == "denied" ? "o Windows não deixa o Arara usar o microfone" : "o microfone não abriu"; return; }
        watch.Packet();
        running = true;
        thread = new Thread(Run) { IsBackground = true, Name = "MicRelay", Priority = ThreadPriority.AboveNormal };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    public void Stop()
    {
        running = false;
        thread?.Join(1000);
        mic.Stop();
    }

    void Run()
    {
        IAudioClient? client = null;
        try
        {
            client = Endpoints.Activate(CableId);
            var fmt = Endpoints.Pcm16(Rate);
            int hr = client.Initialize(0, Endpoints.AutoConvert, 1_000_000, 0, fmt, IntPtr.Zero);
            Marshal.FreeHGlobal(fmt);
            Marshal.ThrowExceptionForHR(hr);
            client.GetBufferSize(out var size);
            var iid = typeof(IAudioRenderClient).GUID;
            Marshal.ThrowExceptionForHR(client.GetService(ref iid, out var s));
            var render = (IAudioRenderClient)s;
            Marshal.ThrowExceptionForHR(client.Start());
            while (running && mic.Error is null)
            {
                if (!packets.TryDequeue(out var p)) { Thread.Sleep(5); continue; }
                Marshal.ThrowExceptionForHR(client.GetCurrentPadding(out var padding));
                if (padding > MaxQueued) continue;
                var frames = (int)Math.Min(p.Length, size - padding);
                if (frames <= 0 || render.GetBuffer((uint)frames, out var data) != 0) continue;
                Marshal.Copy(p, 0, data, frames);
                render.ReleaseBuffer((uint)frames, 0);
            }
            client.Stop();
        }
        catch (Exception e)
        {
            error = "o VB-Cable não recebeu o som";
            Log.Debug($"relay: cable failed 0x{e.HResult:X8}");
        }
        finally { if (client is not null) Marshal.ReleaseComObject(client); }
    }
}
