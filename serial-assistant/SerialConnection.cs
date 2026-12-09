using System;
using System.IO;
using System.IO.Ports;

namespace SerialAssistant
{
    internal sealed class SerialConnection : IDisposable
    {
        private const int ReadChunkSize = 8192;
        private readonly object operationLock = new object();
        private readonly object notificationLock = new object();
        private volatile SerialPort port;
        private SerialPort portPendingClose;
        private Stream portStream;
        private bool disposed;

        // Notifications run on the serial port's background thread. Subscribers
        // should enqueue work without calling back into the connection.
        public event Action<DateTime, byte[]> DataReceived;
        public event Action<string> ErrorReceived;

        public bool IsOpen
        {
            get
            {
                SerialPort current = port;
                return current != null && current.IsOpen;
            }
        }

        public static string[] GetPortNames()
        {
            return SerialPort.GetPortNames();
        }

        public void Open(string portName, int baudRate, int dataBits, Parity parity,
            StopBits stopBits, Handshake handshake)
        {
            lock (operationLock)
            {
                if (disposed)
                {
                    throw new ObjectDisposedException("SerialConnection");
                }

                if (IsOpen)
                {
                    throw new InvalidOperationException("请先关闭当前串口。");
                }

                ClosePort();
                SerialPort candidate = new SerialPort(portName, baudRate, parity, dataBits, stopBits);
                lock (notificationLock)
                {
                    port = candidate;
                }
                try
                {
                    candidate.Handshake = handshake;
                    candidate.ReadTimeout = 250;
                    candidate.WriteTimeout = 1000;
                    candidate.DataReceived += OnDataReceived;
                    candidate.ErrorReceived += OnErrorReceived;
                    candidate.Open();
                    portStream = candidate.BaseStream;
                }
                catch (Exception openError)
                {
                    try
                    {
                        ClosePort();
                    }
                    catch (Exception cleanupError)
                    {
                        openError.Data["SerialPortCleanupError"] = cleanupError;
                    }
                    throw;
                }
            }
        }

        public void Close()
        {
            lock (operationLock)
            {
                ClosePort();
            }
        }

        public void Write(byte[] data)
        {
            if (data == null)
            {
                throw new ArgumentNullException("data");
            }

            lock (operationLock)
            {
                SerialPort current = port;
                if (current == null || !current.IsOpen)
                {
                    throw new InvalidOperationException("请先打开串口。");
                }

                current.Write(data, 0, data.Length);
            }
        }

        public void Dispose()
        {
            lock (operationLock)
            {
                disposed = true;
                ClosePort();
            }
        }

        private void ClosePort()
        {
            SerialPort current;
            lock (notificationLock)
            {
                current = port ?? portPendingClose;
                port = null;
            }
            portPendingClose = null;
            if (current != null)
            {
                current.DataReceived -= OnDataReceived;
                current.ErrorReceived -= OnErrorReceived;

                if (portStream == null && current.IsOpen)
                {
                    try
                    {
                        portStream = current.BaseStream;
                    }
                    catch (InvalidOperationException)
                    {
                        // The stream closed during open or device removal.
                    }
                }

                try
                {
                    current.Dispose();
                }
                catch (Exception closeError)
                {
                    if (portStream == null)
                    {
                        portPendingClose = current;
                        throw;
                    }

                    try
                    {
                        DisposeStream();
                    }
                    catch (Exception streamError)
                    {
                        closeError.Data["SerialStreamCleanupError"] = streamError;
                    }
                    throw;
                }
            }

            DisposeStream();
        }

        private void DisposeStream()
        {
            if (portStream != null)
            {
                // Keep the stream available for a retry when disposal fails.
                portStream.Dispose();
                portStream = null;
            }
        }

        private void OnDataReceived(object sender, SerialDataReceivedEventArgs args)
        {
            SerialPort source = (SerialPort)sender;
            while (ReferenceEquals(port, source))
            {
                byte[] data;
                int count;
                DateTime timestamp;
                try
                {
                    int available = Math.Min(source.BytesToRead, ReadChunkSize);
                    if (available <= 0)
                    {
                        return;
                    }

                    data = new byte[available];
                    count = source.Read(data, 0, data.Length);
                    timestamp = DateTime.Now;
                }
                catch (TimeoutException)
                {
                    return;
                }
                catch (IOException error)
                {
                    ReportError(source, "串口读取失败。" + error.Message);
                    return;
                }
                catch (UnauthorizedAccessException error)
                {
                    ReportError(source, "串口读取失败。" + error.Message);
                    return;
                }
                catch (InvalidOperationException error)
                {
                    ReportError(source, "串口读取失败。" + error.Message);
                    return;
                }

                if (count == 0)
                {
                    return;
                }

                if (count != data.Length)
                {
                    Array.Resize(ref data, count);
                }

                lock (notificationLock)
                {
                    Action<DateTime, byte[]> handler = DataReceived;
                    if (handler != null && ReferenceEquals(port, source))
                    {
                        handler(timestamp, data);
                    }
                }
            }
        }

        private void OnErrorReceived(object sender, SerialErrorReceivedEventArgs args)
        {
            ReportError((SerialPort)sender, "串口通信错误（" + args.EventType + "）");
        }

        private void ReportError(SerialPort source, string message)
        {
            lock (notificationLock)
            {
                Action<string> handler = ErrorReceived;
                if (handler != null && ReferenceEquals(port, source))
                {
                    handler(message);
                }
            }
        }
    }
}
