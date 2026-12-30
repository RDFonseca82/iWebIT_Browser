using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

const string pipeName = "iWebIT.SecureBrowser.Telemetry.v1";
const int maxMessageBytes = 1024 * 1024;
var logPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
    "iWebIT",
    "Web Control",
    "Logs",
    "native-host.log");

Log("Native Host iniciado. PID=" + Environment.ProcessId + ", User=" + Environment.UserName + ".");

NamedPipeClientStream? pipe = null;
StreamWriter? writer = null;
var messageCount = 0;

try
{
    await using var input = Console.OpenStandardInput();
    var lengthBuffer = new byte[4];

    while (true)
    {
        if (!await ReadExactlyAsync(input, lengthBuffer))
        {
            Log("stdin terminou; Native Messaging encerrou a ligação.");
            break;
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(lengthBuffer);
        if (length == 0 || length > maxMessageBytes)
        {
            Log("Mensagem rejeitada por tamanho inválido: " + length + " bytes.");
            break;
        }

        var messageLength = checked((int)length);
        var payload = new byte[messageLength];
        if (!await ReadExactlyAsync(input, payload))
        {
            Log("Payload incompleto recebido do browser.");
            break;
        }

        using var document = JsonDocument.Parse(payload);
        var line = document.RootElement.GetRawText();
        messageCount++;
        Log("Mensagem recebida: #" + messageCount + ", " + Describe(document.RootElement) + ".");

        try
        {
            if (pipe is null || !pipe.IsConnected)
            {
                writer?.Dispose();
                pipe?.Dispose();
                Log("A ligar ao named pipe " + pipeName + ".");
                pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(1500);
                writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true)
                {
                    AutoFlush = true,
                    NewLine = "\n"
                };
                Log("Named pipe ligado.");
            }

            await writer.WriteLineAsync(line);
            Log("Mensagem encaminhada para o Runtime.");
        }
        catch (IOException exception)
        {
            Log("Falha na ligação ao Runtime; a mensagem não foi encaminhada.", exception);
            writer?.Dispose();
            pipe?.Dispose();
            writer = null;
            pipe = null;
        }
        catch (Exception exception)
        {
            Log("Falha inesperada ao encaminhar mensagem.", exception);
            writer?.Dispose();
            pipe?.Dispose();
            writer = null;
            pipe = null;
        }
    }
}
catch (JsonException exception)
{
    Log("JSON inválido recebido do browser.", exception);
    return 2;
}
catch (Exception exception)
{
    Log("Native Host terminou com erro.", exception);
    return 3;
}
finally
{
    writer?.Dispose();
    pipe?.Dispose();
    Log("Native Host terminado. Mensagens recebidas=" + messageCount + ".");
}

return 0;

static string Describe(JsonElement root)
{
    var type = root.TryGetProperty("type", out var typeValue)
        ? typeValue.GetString()
        : null;
    var family = root.TryGetProperty("browserFamily", out var familyValue)
        ? familyValue.GetString()
        : null;
    var version = root.TryGetProperty("extensionVersion", out var versionValue)
        ? versionValue.GetString()
        : null;

    return "Type=" + (type ?? "unknown") +
           ", Browser=" + (family ?? "unknown") +
           ", ExtensionVersion=" + (version ?? "unknown");
}

static void Log(string message, Exception? exception = null)
{
    try
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "iWebIT",
            "Web Control",
            "Logs",
            "native-host.log");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var line = DateTimeOffset.UtcNow.ToString("O") + " [NativeHost] " + message;
        if (exception is not null)
            line += Environment.NewLine + exception;
        File.AppendAllText(
            path,
            line + Environment.NewLine,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
    catch
    {
        // Native host diagnostics must never break the browser protocol.
    }
}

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
