using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace WebRTCStreamSDK.Multiplayer.Internal
{
    /// <summary>
    /// The connection to the multiplayer server: TCP for what must arrive, UDP for what is replaced 30 times a second.
    /// Connects again by itself until it is disposed. Received messages wait until the main thread takes them.
    /// </summary>
    internal sealed class MultiplayerClient : IDisposable
    {
        public const string Connected = "_connected";
        public const string Lost = "_lost";

        private const int ConnectTimeoutMs = 3000;
        private const int SilenceMs = 5000; // the server sends a beat every second
        private const int RetryMs = 1000;

        private readonly string _host;
        private readonly int _port;
        private readonly ConcurrentQueue<string> _received = new ConcurrentQueue<string>();
        private readonly ManualResetEventSlim _closed = new ManualResetEventSlim();
        private volatile TcpClient _tcp;
        private volatile UdpClient _udp;

        public MultiplayerClient(string host, int port)
        {
            _host = host;
            _port = port;
            new Thread(Run) { IsBackground = true, Name = "Multiplayer TCP" }.Start();
        }

        public bool TryReceive(out string json) => _received.TryDequeue(out json);

        /// <summary>Returns false if there is no connection.</summary>
        public bool SendReliable(string json)
        {
            var tcp = _tcp;
            if (tcp == null) return false;
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(json + "\n");
                tcp.GetStream().Write(data, 0, data.Length);
                return true;
            }
            catch (Exception e) when (e is IOException || e is InvalidOperationException || e is SocketException)
            {
                tcp.Close(); // Run() notices, and connects again
                return false;
            }
        }

        public void SendFast(string json)
        {
            var udp = _udp;
            if (udp == null) return;
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(json);
                udp.Send(data, data.Length);
            }
            catch (Exception e) when (e is SocketException || e is ObjectDisposedException) { } // the next one replaces it
        }

        public void Dispose()
        {
            _closed.Set();
            _tcp?.Close();
            _udp?.Close();
        }

        private void Run()
        {
            while (!_closed.IsSet)
            {
                bool connected = false;
                var tcp = new TcpClient(AddressFamily.InterNetwork) { NoDelay = true, SendTimeout = 2000, ReceiveTimeout = SilenceMs };
                UdpClient udp = null;
                try
                {
                    if (!tcp.ConnectAsync(_host, _port).Wait(ConnectTimeoutMs)) throw new TimeoutException();

                    udp = new UdpClient(AddressFamily.InterNetwork);
                    udp.Connect(((IPEndPoint)tcp.Client.RemoteEndPoint).Address, _port);
                    var listening = udp;
                    new Thread(() => ListenUdp(listening)) { IsBackground = true, Name = "Multiplayer UDP" }.Start();

                    _udp = udp;
                    _tcp = tcp;
                    connected = true;
                    _received.Enqueue("{\"t\":\"" + Connected + "\"}");

                    using (var reader = new StreamReader(tcp.GetStream(), Encoding.UTF8))
                    {
                        string line;
                        while (!_closed.IsSet && (line = reader.ReadLine()) != null) _received.Enqueue(line);
                    }
                }
                catch (Exception e) when (e is IOException || e is SocketException || e is AggregateException ||
                                          e is TimeoutException || e is InvalidOperationException) { } // tried again below
                finally
                {
                    _tcp = null;
                    _udp = null;
                    tcp.Close();
                    udp?.Close();
                }
                if (connected) _received.Enqueue("{\"t\":\"" + Lost + "\"}");
                _closed.Wait(RetryMs);
            }
        }

        private void ListenUdp(UdpClient udp)
        {
            var from = new IPEndPoint(IPAddress.Any, 0);
            while (!_closed.IsSet)
            {
                try { _received.Enqueue(Encoding.UTF8.GetString(udp.Receive(ref from))); }
                catch (ObjectDisposedException) { return; }
                catch (SocketException)
                {
                    // Windows reports here that the server's port was closed for a moment.
                    if (_udp != udp) return;
                    Thread.Sleep(10);
                }
            }
        }
    }
}
