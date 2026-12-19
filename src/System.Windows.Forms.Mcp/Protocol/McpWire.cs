// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace WinFormsNT.Mcp;

/// <summary>
///  JSON-RPC 2.0 messages, one per line (UTF-8, '\n'), over a stream: the pipe between winforms-nt mcp and an
///  application, and the standard input and output of the MCP server. Shared source.
/// </summary>
internal sealed class McpWire : IDisposable
{
    private readonly Stream _stream;
    private readonly StreamReader _reader;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private static readonly byte[] s_newLine = [(byte)'\n'];

    /// <summary>
    ///  Compact JSON that keeps quotes and non-ASCII text readable (\" rather than \u0022): what an agent reads costs
    ///  tokens. Never embedded in HTML, so the relaxed escaping is safe.
    /// </summary>
    public static readonly System.Text.Json.JsonSerializerOptions Compact = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public McpWire(Stream stream)
        : this(stream, stream)
    {
    }

    public McpWire(Stream input, Stream output)
    {
        _stream = output;
        _reader = new StreamReader(input, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false, bufferSize: 65536, leaveOpen: true);
    }

    /// <summary>The next message, or <see langword="null"/> at the end of the stream. Lines that are not JSON objects are skipped.</summary>
    public async Task<JsonObject?> ReadAsync(CancellationToken cancellation = default)
    {
        while (true)
        {
            string? line = await _reader.ReadLineAsync(cancellation).ConfigureAwait(false);
            if (line is null)
            {
                return null;
            }

            if (line.Length == 0)
            {
                continue;
            }

            try
            {
                if (JsonNode.Parse(line) is JsonObject message)
                {
                    return message;
                }
            }
            catch (System.Text.Json.JsonException)
            {
                // Not JSON: ignored, as MCP clients ignore stray output.
            }
        }
    }

    public async Task WriteAsync(JsonObject message, CancellationToken cancellation = default)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(message.ToJsonString(Compact));
        await _writeLock.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            await _stream.WriteAsync(bytes, cancellation).ConfigureAwait(false);
            await _stream.WriteAsync(s_newLine, cancellation).ConfigureAwait(false);
            await _stream.FlushAsync(cancellation).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public void Dispose()
    {
        _reader.Dispose();
        _writeLock.Dispose();
    }

    public static JsonObject Request(JsonNode? id, string method, JsonObject? parameters = null)
    {
        var message = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["method"] = method };
        if (parameters is not null)
        {
            message["params"] = parameters;
        }

        return message;
    }

    public static JsonObject Notification(string method, JsonObject? parameters = null)
    {
        var message = new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method };
        if (parameters is not null)
        {
            message["params"] = parameters;
        }

        return message;
    }

    public static JsonObject Result(JsonNode? id, JsonNode? result)
        => new() { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["result"] = result ?? new JsonObject() };

    public static JsonObject Error(JsonNode? id, int code, string message, JsonNode? data = null)
    {
        var error = new JsonObject { ["code"] = code, ["message"] = message };
        if (data is not null)
        {
            error["data"] = data;
        }

        return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["error"] = error };
    }

    /// <summary>
    ///  A JSON number as a double, whatever it was made from (parsed text, or an int/long/double put into a node):
    ///  without the serializer, which trimmed applications may not have.
    /// </summary>
    public static double Number(JsonNode node)
        => double.Parse(node.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>JSON-RPC error codes.</summary>
    public const int ParseError = -32700;
    public const int InvalidRequest = -32600;
    public const int MethodNotFound = -32601;
    public const int InvalidParams = -32602;
    public const int InternalError = -32603;

    /// <summary>A tool failed (the target does not exist, a value cannot be converted...): the message says why.</summary>
    public const int ToolFailed = -32000;

    /// <summary>The token of hello is wrong, or a call came before hello.</summary>
    public const int Unauthorized = -32001;

    /// <summary>The application is read-only (WINFORMS_NT_MCP_READONLY) and the tool changes something.</summary>
    public const int ReadOnly = -32002;

    /// <summary>The UI thread did not run the request in time.</summary>
    public const int Busy = -32003;
}

/// <summary>An error a tool reports to its caller, with a message meant for a person (or an agent).</summary>
internal sealed class McpToolException(string message, int code = McpWire.ToolFailed) : Exception(message)
{
    public int Code { get; } = code;
}
