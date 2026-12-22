using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Net.Code.Pdf.Mcp;

/// <summary>
/// The <c>netpdf mcp</c> server (the official MCP C# SDK, <c>ModelContextProtocol.Core</c>): the tools of
/// <see cref="NetPdfTools"/>, the resources and the prompt of <see cref="NetPdfDocs"/>, over newline-delimited
/// JSON-RPC on a pair of streams (stdin and stdout for the command) until the input ends. Logs go to the log writer
/// (stderr), never to the output stream: that carries the protocol only.
/// </summary>
internal static class NetPdfMcpServer
{
    public const string ServerName = "netpdf";

    public static async Task RunAsync(
        Stream input,
        Stream output,
        TextWriter log,
        McpRoot root,
        bool allowWrite,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(root);

        using var loggerFactory = new TextWriterLoggerFactory(log);
        var options = CreateOptions(new NetPdfTools(root, allowWrite));
        var streams = new DrainingStreams(input, output);
        await using var transport = new StreamServerTransport(streams.Input, streams.Output, ServerName, loggerFactory);
        await using var server = McpServer.Create(transport, options, loggerFactory);
        await log.WriteLineAsync(
            $"netpdf mcp: serving '{root.FullPath}', {(allowWrite ? "writing allowed (render)" : "read-only")}.").ConfigureAwait(false);
        await log.FlushAsync(cancellationToken).ConfigureAwait(false);
        await server.RunAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static McpServerOptions CreateOptions(NetPdfTools tools)
    {
        var version = typeof(NetPdfMcpServer).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";
        var toolList = tools.Tools.Select(tool => new Tool
        {
            Name = tool.Name,
            Description = tool.Description,
            InputSchema = JsonDocument.Parse(tool.InputSchema).RootElement.Clone(),
            Annotations = new ToolAnnotations
            {
                ReadOnlyHint = tool.ReadOnly,
                DestructiveHint = false,
                IdempotentHint = tool.ReadOnly,
                OpenWorldHint = false,
            },
        }).ToList();

        return new McpServerOptions
        {
            ServerInfo = new Implementation { Name = ServerName, Version = version },
            ServerInstructions =
                "netpdf renders PDFs from Markdown templates and JSON data. Get the prompt 'author-template' (or read the " +
                "resource netpdf://docs/author-template) for the authoring loop, and read the resources for the " +
                "template format, its checks and the layout report. " +
                "Paths are relative to the server's root; only 'render' writes, when the server allows it.",
            Handlers = new McpServerHandlers
            {
                ListToolsHandler = (_, _) => ValueTask.FromResult(new ListToolsResult { Tools = toolList }),
                CallToolHandler = (request, cancellationToken) =>
                {
                    var name = request.Params?.Name ?? string.Empty;
                    if (!tools.Tools.Any(tool => tool.Name == name))
                    {
                        throw new McpProtocolException($"Unknown tool '{name}'.", McpErrorCode.InvalidParams);
                    }

                    var outcome = tools.Call(name, request.Params!.Arguments, cancellationToken);
                    return ValueTask.FromResult(new CallToolResult
                    {
                        Content = [new TextContentBlock { Text = outcome.Json }],
                        IsError = outcome.IsError,
                    });
                },
                ListResourcesHandler = (_, _) => ValueTask.FromResult(new ListResourcesResult
                {
                    Resources = [.. NetPdfDocs.Resources.Select(resource => new Resource
                    {
                        Uri = resource.Uri,
                        Name = resource.Name,
                        Title = resource.Title,
                        Description = resource.Description,
                        MimeType = "text/markdown",
                    })],
                }),
                ReadResourceHandler = (request, _) =>
                {
                    var uri = request.Params?.Uri;
                    var resource = NetPdfDocs.Resources.FirstOrDefault(resource => resource.Uri == uri)
                        ?? throw new McpProtocolException($"Unknown resource '{uri}'.", McpErrorCode.ResourceNotFound);
                    return ValueTask.FromResult(new ReadResourceResult
                    {
                        Contents = [new TextResourceContents { Uri = resource.Uri, MimeType = "text/markdown", Text = resource.Read() }],
                    });
                },
                ListPromptsHandler = (_, _) => ValueTask.FromResult(new ListPromptsResult
                {
                    Prompts = [new Prompt { Name = NetPdfDocs.PromptName, Title = "Author a template", Description = NetPdfDocs.PromptDescription }],
                }),
                GetPromptHandler = (request, _) =>
                {
                    var name = request.Params?.Name;
                    if (name != NetPdfDocs.PromptName)
                    {
                        throw new McpProtocolException($"Unknown prompt '{name}'.", McpErrorCode.InvalidParams);
                    }

                    return ValueTask.FromResult(new GetPromptResult
                    {
                        Description = NetPdfDocs.PromptDescription,
                        Messages = [new PromptMessage { Role = Role.User, Content = new TextContentBlock { Text = NetPdfDocs.AuthorTemplatePrompt() } }],
                    });
                },
            },
        };
    }

    /// <summary>Writes warnings and errors of the SDK to a text writer (stderr), one line each.</summary>
    private sealed class TextWriterLoggerFactory(TextWriter writer) : ILoggerFactory, ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new TextWriterLogger(writer, categoryName);

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public void Dispose()
        {
        }

        private sealed class TextWriterLogger(TextWriter writer, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (!IsEnabled(logLevel))
                {
                    return;
                }

                lock (writer)
                {
                    writer.WriteLine($"netpdf mcp: {logLevel} {category}: {formatter(state, exception)}");
                    if (exception is not null)
                    {
                        writer.WriteLine(exception.Message);
                    }

                    writer.Flush();
                }
            }
        }
    }
}
