using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace CosmosMonitor.Infrastructure.Network;

/// <summary>Respuesta de un servidor DNS a una consulta tipo A.</summary>
/// <param name="Responded">El servidor contestó (aunque sea "el nombre no existe").</param>
/// <param name="ResponseCode">0 = bien, 2 = fallo del servidor, 3 = el nombre no existe.</param>
/// <param name="Addresses">Direcciones IPv4 devueltas.</param>
public sealed record DnsAnswer(bool Responded, int ResponseCode, IReadOnlyList<IPAddress> Addresses, TimeSpan Latency)
{
    public const int NoError = 0;
    public const int ServerFailure = 2;
    public const int NameError = 3;

    public static DnsAnswer NoResponse { get; } = new(false, -1, [], TimeSpan.Zero);

    /// <summary>El servidor DNS está funcionando (respondió y no dijo "fallo del servidor").</summary>
    public bool ServerHealthy => Responded && ResponseCode is NoError or NameError;
}

/// <summary>
/// Consulta DNS directa (UDP 53) a un servidor concreto, sin pasar por la caché de Windows.
/// Así se sabe si ESE servidor responde ahora, y no lo que Windows recordaba de antes.
/// Solo lectura: una pregunta tipo A, nada más.
/// </summary>
public static class DnsQuery
{
    public static async Task<DnsAnswer> QueryAsync(IPAddress server, string name, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var id = (ushort)Random.Shared.Next(ushort.MaxValue);
        var packet = BuildQuery(id, name);

        using var udp = new UdpClient(server.AddressFamily);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        var start = TimeProvider.System.GetTimestamp();

        try
        {
            await udp.SendAsync(packet, new IPEndPoint(server, 53), cts.Token);
            while (true)
            {
                var result = await udp.ReceiveAsync(cts.Token);
                var answer = Parse(result.Buffer, id, TimeProvider.System.GetElapsedTime(start));
                if (answer is not null)
                    return answer;
                // Respuesta con otro id: se ignora y se sigue esperando.
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return DnsAnswer.NoResponse;
        }
        catch (SocketException)
        {
            return DnsAnswer.NoResponse;
        }
    }

    public static byte[] BuildQuery(ushort id, string name)
    {
        var bytes = new List<byte>(32 + name.Length);
        bytes.AddRange([(byte)(id >> 8), (byte)id, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0]); // RD=1, 1 pregunta
        foreach (var label in name.TrimEnd('.').Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            var ascii = Encoding.ASCII.GetBytes(label);
            if (ascii.Length > 63)
                throw new ArgumentException("Etiqueta DNS demasiado larga.", nameof(name));
            bytes.Add((byte)ascii.Length);
            bytes.AddRange(ascii);
        }
        bytes.AddRange([0, 0, 1, 0, 1]); // fin del nombre, tipo A, clase IN
        return bytes.ToArray();
    }

    public static DnsAnswer? Parse(byte[] data, ushort expectedId, TimeSpan latency)
    {
        if (data.Length < 12 || BinaryPrimitives.ReadUInt16BigEndian(data) != expectedId)
            return null;

        var flags = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(2));
        var rcode = flags & 0x0F;
        var questions = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(4));
        var answers = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(6));
        var addresses = new List<IPAddress>();

        try
        {
            var pos = 12;
            for (var i = 0; i < questions; i++)
                pos = SkipName(data, pos) + 4;

            for (var i = 0; i < answers; i++)
            {
                pos = SkipName(data, pos);
                var type = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(pos));
                var length = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(pos + 8));
                pos += 10;
                if (type == 1 && length == 4)
                    addresses.Add(new IPAddress(data.AsSpan(pos, 4)));
                pos += length;
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            // Respuesta cortada: vale lo que se haya leído; el servidor igual respondió.
        }

        return new DnsAnswer(true, rcode, addresses, latency);
    }

    private static int SkipName(byte[] data, int pos)
    {
        while (true)
        {
            var len = data[pos];
            if (len == 0)
                return pos + 1;
            if ((len & 0xC0) == 0xC0)
                return pos + 2; // puntero de compresión
            pos += len + 1;
        }
    }

    /// <summary>IP de red privada o reservada (no se puede alcanzar desde internet).</summary>
    public static bool IsPrivate(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        if (b.Length != 4)
            return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || IPAddress.IsLoopback(ip);

        return b[0] == 10
            || b[0] == 127
            || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254)
            || (b[0] == 100 && b[1] >= 64 && b[1] <= 127);
    }
}
