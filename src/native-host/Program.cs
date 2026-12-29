using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

const string pipeName = "iWebIT.SecureBrowser.Telemetry.v1";
const int maxMessageBytes = 1024 * 1024;

NamedPipeClientStream? pipe = null;
StreamWriter? writer = null;

try
{
    await using var input = Console.OpenStandardInput();
    var lengthBuffer = new byte[4];

    while (true)
    {
        if (!await ReadExactlyAsync(input, lengthBuffer))
            break;

        var length = BinaryPrimitives.ReadUInt32LittleEndian(lengthBuffer);
        if (length == 0 || length > maxMessageBytes)
            break;

        var messageLength = checked((int)length);\n        var payload = new byte[messageLength];
        if (!await ReadExactlyAsync(input, payload))
            break;

        using var document = JsonDocument.Parse(payload);
        var line = document.RootElement.GetRawText();

        try
        {
            if (pipe is null || !pipe.IsConnected)
            {
                writer?.Dispose();
                pipe?.Dispose();
                pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(1500);
                writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true)
                {
                    AutoFlush = true,
                    NewLine = "\n"
                };
            }

            await writer.WriteLineAsync(line);
        }
        catch (IOException)
        {
            writer?.Dispose();
            pipe?.Dispose();
            writer = null;
            pipe = null;
        }
    }
}
catch (JsonException)
{
    return 2;
}
finally
{
    writer?.Dispose();
    pipe?.Dispose();
}

return 0;

static async Task<bool> ReadExactlyAsync(Stream stream, byte[] buffer)
{
    var offset = 0;
    while (offset < buffer.Length)
    {
        var read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset));
        if (read == 0)
            return false;
        offset += read;
    }

    return true;
}