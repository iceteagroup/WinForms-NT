// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Runtime.Serialization;

namespace System.Windows.Forms;

public abstract partial class AxHost
{
    /// <summary>
    ///  The persisted state of an ActiveX control. WinForms-NT cannot load ActiveX controls: the state is kept as the
    ///  opaque bytes read from a stream or a resource (designer <c>OcxState</c> values), and written back unchanged.
    /// </summary>
    [TypeConverter(typeof(TypeConverter))]
    [Serializable]
    public class State : ISerializable, IDisposable
    {
        private readonly byte[] _buffer;

        public State(Stream ms, int storageType, bool manualUpdate, string? licKey)
        {
            ArgumentNullException.ThrowIfNull(ms);
            using MemoryStream copy = new();
            ms.CopyTo(copy);
            _buffer = copy.ToArray();
        }

        internal State(Stream ms)
            : this(ms, 0, false, null)
        {
        }

        protected State(SerializationInfo info, StreamingContext context)
        {
            _buffer = info.GetValue("Data", typeof(byte[])) as byte[] ?? [];
        }

        internal void Save(Stream stream) => stream.Write(_buffer);

        void ISerializable.GetObjectData(SerializationInfo si, StreamingContext context) => si.AddValue("Data", _buffer);

        protected virtual void Dispose(bool disposing)
        {
        }

        public void Dispose()
        {
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }

    /// <summary>
    ///  Not supported: COM connection points do not exist. The constructor throws
    ///  <see cref="PlatformNotSupportedException"/>.
    /// </summary>
    public class ConnectionPointCookie
    {
        public ConnectionPointCookie(object source, object sink, Type eventInterface)
        {
            throw new PlatformNotSupportedException(NTObsoletions.ActiveXMessage);
        }

        public void Disconnect()
        {
        }

        ~ConnectionPointCookie()
        {
        }
    }
}
