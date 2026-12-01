using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using Unity.WebRTC;

namespace WebRTCStreamSDK.Internal
{
    /// <summary>
    /// Wraps RTCPeerConnection creation, offer/answer exchange and bitrate control.
    /// Needs a MonoBehaviour "runner" purely to host coroutines.
    /// Prefers H.264 so that hardware encoding can be used where supported.
    /// Accepts the browser's "control" data channel.
    /// </summary>
    internal class WebRTCSession
    {
        public event Action<RTCIceCandidate> OnIceCandidate;
        public event Action<RTCPeerConnectionState> OnConnectionStateChange;
        public event Action OnDataChannelOpen;
        public event Action OnDataChannelClose;
        public event Action<string> OnDataChannelMessage;

        private readonly MonoBehaviour _runner;
        private RTCPeerConnection _pc;
        private RTCDataChannel _dataChannel;
        private RTCDataChannel _controlChannel; // opened by the browser dashboard
        public bool UdpOnly { get; set; }

        public bool IsDataChannelOpen => _dataChannel != null && _dataChannel.ReadyState == RTCDataChannelState.Open;

        public WebRTCSession(MonoBehaviour runner)
        {
            _runner = runner;
        }

        public void CreateAndSendOffer(MediaStream stream, string[] stunServers, int bitrateKbps, int targetFPS, Action<string> onOfferReady)
        {
            _runner.StartCoroutine(CreateOfferRoutine(stream, stunServers, bitrateKbps, targetFPS, onOfferReady));
        }

        public void SetRemoteAnswer(string sdp)
        {
            _runner.StartCoroutine(SetRemoteAnswerRoutine(sdp));
        }

        public void AddRemoteIce(string candidate, string sdpMid, int sdpMLineIndex)
        {
            if (_pc == null) return;
            if (UdpOnly && !IsUdpCandidate(candidate)) return;
            _pc.AddIceCandidate(new RTCIceCandidate(new RTCIceCandidateInit
            {
                candidate = candidate,
                sdpMid = sdpMid,
                sdpMLineIndex = (ushort?)sdpMLineIndex
            }));
        }

        /// <summary>Sends a string over the "telemetry" data channel, if it's open.</summary>
        public void SendData(string payload)
        {
            if (IsDataChannelOpen) _dataChannel.Send(payload);
        }

        public void Dispose()
        {
            _controlChannel?.Close();
            _controlChannel = null;
            _dataChannel?.Close();
            _dataChannel = null;
            _pc?.Dispose();
            _pc = null;
        }

        private static bool IsUdpCandidate(string candidate)
        {
            return !string.IsNullOrEmpty(candidate) &&
                candidate.IndexOf(" UDP ", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // NOTE: RTCSessionDescriptionAsyncOperation / RTCSetSessionDescriptionAsyncOperation
        // do NOT implement GetAwaiter() — always "yield return", never "await".
        private IEnumerator CreateOfferRoutine(MediaStream stream, string[] stunServers, int bitrateKbps, int targetFPS, Action<string> onOfferReady)
        {
            var config = new RTCConfiguration
            {
                iceServers = new[] { new RTCIceServer { urls = stunServers } }
            };
            var pc = new RTCPeerConnection(ref config);
            _pc = pc;

            pc.OnIceCandidate = candidate =>
            {
                if (candidate == null || string.IsNullOrEmpty(candidate.Candidate)) return;
                if (UdpOnly && !IsUdpCandidate(candidate.Candidate)) return;
                OnIceCandidate?.Invoke(candidate);
            };
            pc.OnConnectionStateChange = state => OnConnectionStateChange?.Invoke(state);

            // The browser opens a "control" channel on the live connection.
            // Its messages use the same JSON as the telemetry channel, so they go to the same handler.
            pc.OnDataChannel = channel =>
            {
                if (channel.Label != "control") return;
                _controlChannel = channel;
                channel.OnMessage = bytes => OnDataChannelMessage?.Invoke(System.Text.Encoding.UTF8.GetString(bytes));
            };

            // Per-player control/telemetry channel. Must be created before CreateOffer()
            // so it's included in the SDP.
            _dataChannel = pc.CreateDataChannel("telemetry");
            _dataChannel.OnOpen += () => OnDataChannelOpen?.Invoke();
            _dataChannel.OnClose += () => OnDataChannelClose?.Invoke();
            _dataChannel.OnMessage += bytes => OnDataChannelMessage?.Invoke(System.Text.Encoding.UTF8.GetString(bytes));

            foreach (var track in stream.GetTracks())
            {
                RTCRtpSender sender = pc.AddTrack(track, stream);
                if (track.Kind == TrackKind.Video) PreferH264(pc, sender);
                _runner.StartCoroutine(SetBitrateRoutine(pc, sender, bitrateKbps, targetFPS));
            }

            RTCSessionDescriptionAsyncOperation offerOp = pc.CreateOffer();
            yield return offerOp;
            if (_pc != pc) yield break; // disposed while waiting
            if (offerOp.IsError)
            {
                Debug.LogError($"[WebRTCStreamSDK] CreateOffer failed: {offerOp.Error.message}");
                yield break;
            }

            RTCSessionDescription offerDesc = offerOp.Desc;
            RTCSetSessionDescriptionAsyncOperation setLocalOp = pc.SetLocalDescription(ref offerDesc);
            yield return setLocalOp;
            if (_pc != pc) yield break;
            if (setLocalOp.IsError)
            {
                Debug.LogError($"[WebRTCStreamSDK] SetLocalDescription failed: {setLocalOp.Error.message}");
                yield break;
            }

            onOfferReady?.Invoke(offerDesc.sdp);
        }

        // Must run before CreateOffer().
        private static void PreferH264(RTCPeerConnection pc, RTCRtpSender sender)
        {
            var codecs = RTCRtpSender.GetCapabilities(TrackKind.Video).codecs;
            var h264 = codecs.Where(c => c.mimeType == "video/H264").ToArray();
            if (h264.Length == 0)
            {
                Debug.LogWarning("[WebRTCStreamSDK] H.264 unavailable, using default codecs.");
                return;
            }

            // Keep the retransmission and error-correction entries
            var helpers = codecs.Where(c => c.mimeType == "video/rtx" ||
                                            c.mimeType == "video/red" ||
                                            c.mimeType == "video/ulpfec");

            var transceiver = pc.GetTransceivers().First(t => t.Sender == sender);
            var error = transceiver.SetCodecPreferences(h264.Concat(helpers).ToArray());
            if (error != RTCErrorType.None)
                Debug.LogWarning($"[WebRTCStreamSDK] SetCodecPreferences failed: {error}");
        }

        private IEnumerator SetRemoteAnswerRoutine(string sdp)
        {
            if (_pc == null) yield break;

            var desc = new RTCSessionDescription { type = RTCSdpType.Answer, sdp = sdp };
            RTCSetSessionDescriptionAsyncOperation op = _pc.SetRemoteDescription(ref desc);
            yield return op;

            if (op.IsError)
                Debug.LogError($"[WebRTCStreamSDK] SetRemoteDescription failed: {op.Error.message}");
        }

        // NOTE: sender.SetParameters() returns an RTCError *struct* —
        // compare error.errorType to RTCErrorType.None, never the struct itself.
        private IEnumerator SetBitrateRoutine(RTCPeerConnection pc, RTCRtpSender sender, int bitrateKbps, int targetFPS)
        {
            yield return new WaitForSeconds(0.5f);
            if (_pc != pc) yield break;

            RTCRtpSendParameters parameters = sender.GetParameters();
            if (parameters.encodings == null || parameters.encodings.Length == 0) yield break;

            foreach (var enc in parameters.encodings)
            {
                enc.maxBitrate = (ulong)(bitrateKbps * 1000);
                enc.minBitrate = (ulong)(bitrateKbps * 700);
                enc.maxFramerate = (uint)targetFPS;
            }

            RTCError error = sender.SetParameters(parameters);
            if (error.errorType != RTCErrorType.None)
                Debug.LogWarning($"[WebRTCStreamSDK] SetParameters: {error.message}");
        }
    }
}