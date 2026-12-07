// ------------------------------------------------------------------------------------------------
//  <copyright file="HyphaApi.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Modules
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Runtime.CompilerServices;
    using System.Text.Json;
    using System.Text.Json.Serialization.Metadata;
    using System.Threading;
    using System.Threading.Tasks;

    using AGUI.Abstractions;
    using AGUI.Formatting;
    using AGUI.Server;

    using Carter;

    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Http.Features;
    using Microsoft.AspNetCore.Routing;
    using Microsoft.Extensions.AI;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Logging;

    using ModelContextProtocol;
    using ModelContextProtocol.Extensions.Apps;

    using Mycelium.Fabric.Agent.Hypha;

    /// <summary>
    /// The routes of Hypha that Bloom calls: the AG-UI endpoint, which answers a message as a stream of events, and the
    /// history of a conversation. Bloom sends only the new message of a conversation: Fabric keeps the conversation.
    /// </summary>
    public class HyphaApi : ICarterModule
    {
        /// <summary>
        /// The type of the AG-UI activity that gives the MCP App of the result of a tool, as <c>@ag-ui/mcp-apps-middleware</c> names it.
        /// </summary>
        public const string McpAppsActivityType = "mcp-apps";

        /// <summary>
        /// The key of the forwarded properties of a run by which the client says that it shows MCP Apps: its MCP Apps capability,
        /// such as <c>{ "mimeTypes": ["text/html;profile=mcp-app"] }</c>, which Hypha passes on to the Fabric MCP server.
        /// </summary>
        public const string McpAppsProperty = "mcpApps";

        /// <summary>
        /// The route of the AG-UI endpoint.
        /// </summary>
        public const string RunRoute = "/hypha/agui";

        /// <summary>
        /// The route of the history of a conversation.
        /// </summary>
        public const string ThreadRoute = "/hypha/threads/{threadId}";

        /// <summary>
        /// The log template of an answer that has been streamed to its end.
        /// </summary>
        private const string RunCompletedLogTemplate = "Hypha answered run {RunId} of thread {ThreadId}";

        /// <summary>
        /// The identifier of the MCP server of the apps, the only one that Hypha calls, in the <c>mcp-apps</c> activities.
        /// </summary>
        private const string McpServerId = "fabric";

        /// <summary>
        /// The JSON options of the AG-UI types and of the contents of Microsoft.Extensions.AI.
        /// </summary>
        private static readonly JsonSerializerOptions SerializerOptions = CreateSerializerOptions();

        /// <summary>
        /// Writes the events as Server-Sent Events, the transport of AG-UI over HTTP.
        /// </summary>
        private static readonly SseEventStreamFormatter Formatter = new();

        /// <summary>
        /// Writes every message of a conversation, as AG-UI messages, so that Bloom shows the conversation again after a reload.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request, whose route gives the identifier of the conversation.</param>
        /// <returns>A <see cref="Task"/> that completes once the response is written.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <c>null</c>.</exception>
        public static Task GetThread(HttpContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            var threadId = context.Request.RouteValues["threadId"] as string;
            var history = context.RequestServices.GetRequiredService<IHyphaAgent>().GetHistory(threadId);
            List<AGUIMessage> messages = [.. history.SelectMany(ToAGUIMessages)];

            return context.Response.WriteAsJsonAsync(messages, SerializerOptions, context.RequestAborted);
        }

        /// <summary>
        /// Answers the last message of the user of an AG-UI <see cref="RunAgentInput"/>, with the project, the selection and the
        /// user given as context, as a stream of AG-UI events. A client that shows the MCP Apps says so in the <see cref="McpAppsProperty"/>
        /// of its forwarded properties: the result of a tool that has an app is then followed by an <c>mcp-apps</c>
        /// <see cref="ActivitySnapshotEvent"/>, and the batches of changes wait for the decision of the user. A failure of the answer
        /// ends the stream with a <see cref="RunErrorEvent"/>; the client cancels the answer by closing the stream.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request, whose body is the <see cref="RunAgentInput"/>.</param>
        /// <returns>A <see cref="Task"/> that completes once the stream is over.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <c>null</c>.</exception>
        public static async Task RunAgent(HttpContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            var logger = context.RequestServices.GetRequiredService<ILogger<HyphaApi>>();
            var (input, problem) = await ReadInputAsync(context.Request);
            var request = input?.ToChatRequestContext(SerializerOptions);
            var message = request?.Messages.LastOrDefault(chatMessage => chatMessage.Role == ChatRole.User);

            if (message is null)
            {
                problem ??= "The run has no message of the user.";

                if (logger.IsEnabled(LogLevel.Warning))
                {
                    logger.LogWarning("Hypha refused a run: {Problem}", problem);
                }

                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsync(problem, context.RequestAborted);

                return;
            }

            // The AG-UI conversion ends a failed answer with a RunErrorEvent of its own, which the failure then explains.
            var failure = new StrongBox<Exception>();
            var apps = new Dictionary<string, McpAppContent>();
            var appCapability = ReadAppCapability(input, logger);
            var agent = context.RequestServices.GetRequiredService<IHyphaAgent>();
            var answer = agent.RunAsync(input.ThreadId, message, DescribeContext(input.Context), appCapability, context.RequestAborted);
            var updates = RecordFailure(answer, failure, input, logger, context.RequestAborted).Select(update => SetAppsAside(update, apps));
            var events = AddAppActivities(updates.AsAGUIEventStreamAsync(request, context.RequestAborted), apps, context.RequestAborted).Select(runEvent => runEvent is RunErrorEvent ? ExplainFailure(failure.Value) ?? runEvent : runEvent);

            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = Formatter.MediaType;
            context.Response.Headers.CacheControl = "no-cache,no-store";
            context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();

            try
            {
                await Formatter.WriteAsync(events, context.Response.Body, context.RequestAborted);
                await context.Response.Body.FlushAsync(context.RequestAborted);
            }
            catch (OperationCanceledException exception) when (context.RequestAborted.IsCancellationRequested)
            {
                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation(exception, "Hypha stopped run {RunId} of thread {ThreadId}: the client closed the stream", input.RunId, input.ThreadId);
                }

                return;
            }

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(RunCompletedLogTemplate, input.RunId, input.ThreadId);
            }
        }

        /// <summary>
        /// Registers the routes of Hypha.
        /// </summary>
        /// <param name="app">The <see cref="IEndpointRouteBuilder"/> of the host.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="app"/> is <c>null</c>.</exception>
        public void AddRoutes(IEndpointRouteBuilder app)
        {
            ArgumentNullException.ThrowIfNull(app);

            app.MapPost(RunRoute, RunAgent);
            app.MapGet(ThreadRoute, GetThread);
        }

        /// <summary>
        /// Passes on the events of an answer and follows the result of each tool that has an MCP App with an <c>mcp-apps</c>
        /// activity, as <c>@ag-ui/mcp-apps-middleware</c> does.
        /// </summary>
        /// <param name="events">The events of the answer.</param>
        /// <param name="apps">The apps set aside from the answer, by the identifier of their call, taken as their results pass.</param>
        /// <param name="cancellationToken">The cancellation asked by the client.</param>
        /// <returns>The events, with the activities.</returns>
        private static async IAsyncEnumerable<BaseEvent> AddAppActivities(IAsyncEnumerable<BaseEvent> events, Dictionary<string, McpAppContent> apps, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (var runEvent in events.WithCancellation(cancellationToken))
            {
                yield return runEvent;

                if (runEvent is ToolCallResultEvent result && apps.Remove(result.ToolCallId, out var app))
                {
                    yield return ToActivity(app);
                }
            }
        }

        /// <summary>
        /// Converts one message of a conversation to AG-UI messages. The reasoning of an answer, which the AG-UI conversion
        /// leaves out, comes first as a reasoning message, so that Bloom shows it again after a reload.
        /// </summary>
        /// <param name="message">The message of the conversation.</param>
        /// <returns>The reasoning message, when the message has reasoning, then the AG-UI messages of the message.</returns>
        private static IEnumerable<AGUIMessage> ToAGUIMessages(ChatMessage message)
        {
            var reasoning = string.Concat(message.Contents.OfType<TextReasoningContent>().Select(content => content.Text));

            if (!string.IsNullOrWhiteSpace(reasoning))
            {
                yield return new AGUIReasoningMessage { Id = message.MessageId ?? string.Empty, Content = reasoning };
            }

            foreach (var converted in new[] { message }.AsAGUIMessages(SerializerOptions))
            {
                yield return converted;
            }
        }

        /// <summary>
        /// Creates the JSON options of the AG-UI types, which come first, and of the contents of Microsoft.Extensions.AI.
        /// </summary>
        /// <returns>The read-only <see cref="JsonSerializerOptions"/>.</returns>
        private static JsonSerializerOptions CreateSerializerOptions()
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            options.TypeInfoResolverChain.Add(AGUIJsonUtilities.DefaultTypeInfoResolver);
            options.TypeInfoResolverChain.Add(AIJsonUtilities.DefaultOptions.TypeInfoResolver);
            options.TypeInfoResolverChain.Add(new DefaultJsonTypeInfoResolver());
            AGUIJsonUtilities.RegisterInterruptContentTypes(options);
            options.MakeReadOnly();

            return options;
        }

        /// <summary>
        /// Deserializes an MCP Apps capability.
        /// </summary>
        /// <param name="capability">The capability, in JSON.</param>
        /// <returns>The <see cref="McpUiClientCapabilities"/>, or <c>null</c> when the JSON is not one.</returns>
        private static McpUiClientCapabilities DeserializeAppCapability(JsonElement capability)
        {
            try
            {
                return capability.Deserialize<McpUiClientCapabilities>(McpApps.SerializerOptions);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// Writes the context of an AG-UI run as instructions for the LLM, one line per piece of context.
        /// </summary>
        /// <param name="context">The pieces of context, such as the project, the selected elements and the user.</param>
        /// <returns>The instructions, or <c>null</c> when the run has no context.</returns>
        private static string DescribeContext(IEnumerable<AGUIContext> context)
        {
            var lines = context?.Select(piece => $"- {piece.Description}: {piece.Value}").ToList() ?? [];

            return lines.Count == 0 ? null : $"The user works in this context:\n{string.Join('\n', lines)}";
        }

        /// <summary>
        /// Explains to the user the failures whose cause is known: the silence of the LLM, or an LLM that cannot be reached.
        /// </summary>
        /// <param name="failure">The failure of the answer, or <c>null</c> when none was recorded.</param>
        /// <returns>The <see cref="RunErrorEvent"/> that explains the failure, or <c>null</c> when its cause is not known.</returns>
        private static RunErrorEvent ExplainFailure(Exception failure)
        {
            var unreachable = failure;

            while (unreachable is not null and not HttpRequestException)
            {
                unreachable = unreachable.InnerException;
            }

            return failure switch
            {
                TimeoutException => new RunErrorEvent { Code = "silence", Message = failure.Message },
                not null when unreachable is not null => new RunErrorEvent { Code = "llm_unreachable", Message = $"The LLM cannot be reached: {unreachable.Message}" },
                _ => null
            };
        }

        /// <summary>
        /// Waits for the next part of an answer, and records and logs its failure before passing it on.
        /// </summary>
        /// <param name="updates">The parts of the answer.</param>
        /// <param name="failure">Receives the failure of the answer.</param>
        /// <param name="input">The <see cref="RunAgentInput"/> of the run.</param>
        /// <param name="logger">The <see cref="ILogger"/> that logs the failure.</param>
        /// <param name="cancellationToken">The cancellation asked by the client, which is not a failure.</param>
        /// <returns><c>true</c> when a part has come, <c>false</c> at the end of the answer.</returns>
        private static async Task<bool> MoveNextAsync(IAsyncEnumerator<ChatResponseUpdate> updates, StrongBox<Exception> failure, RunAgentInput input, ILogger logger, CancellationToken cancellationToken)
        {
            try
            {
                return await updates.MoveNextAsync();
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                failure.Value = exception;

                if (logger.IsEnabled(LogLevel.Error))
                {
                    logger.LogError(exception, "Hypha failed run {RunId} of thread {ThreadId}", input.RunId, input.ThreadId);
                }

                throw;
            }
        }

        /// <summary>
        /// Reads the MCP Apps capability that the client of a run gives in its forwarded properties. The Fabric MCP server shows
        /// its views only to a client whose capability names the MIME type of the HTML apps, and Hypha asks the same, so that both
        /// agree. Any other capability is left out, with a warning: the run goes on as for a client that does not show the apps.
        /// </summary>
        /// <param name="input">The <see cref="RunAgentInput"/> of the run.</param>
        /// <param name="logger">The <see cref="ILogger"/> that warns about a capability left out.</param>
        /// <returns>The <see cref="McpUiClientCapabilities"/>, or <c>null</c> when the client does not say that it shows the apps.</returns>
        private static McpUiClientCapabilities ReadAppCapability(RunAgentInput input, ILogger logger)
        {
            if (input.ForwardedProperties is not { ValueKind: JsonValueKind.Object } properties || !properties.TryGetProperty(McpAppsProperty, out var capability)
                || capability.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            var appCapability = DeserializeAppCapability(capability);

            if (appCapability?.MimeTypes?.Contains(McpApps.HtmlMimeType) == true)
            {
                return appCapability;
            }

            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning("Hypha left out the MCP Apps capability of run {RunId}, a {ValueKind} value that does not name {MimeType}", input.RunId, capability.ValueKind, McpApps.HtmlMimeType);
            }

            return null;
        }

        /// <summary>
        /// Reads the <see cref="RunAgentInput"/> of a request and checks that it names its conversation and its run.
        /// </summary>
        /// <param name="request">The <see cref="HttpRequest"/>, whose body is JSON.</param>
        /// <returns>The input, or <c>null</c> with the problem that a person reads when the body is not a valid input.</returns>
        private static async Task<(RunAgentInput Input, string Problem)> ReadInputAsync(HttpRequest request)
        {
            RunAgentInput input;

            try
            {
                input = await JsonSerializer.DeserializeAsync<RunAgentInput>(request.Body, SerializerOptions, request.HttpContext.RequestAborted);
            }
            catch (JsonException exception)
            {
                return (null, $"The body is not an AG-UI RunAgentInput: {exception.Message}");
            }

            return input switch
            {
                null => (null, "The body is empty."),
                { ThreadId: var threadId } when string.IsNullOrWhiteSpace(threadId) => (null, "The run has no threadId."),
                { RunId: var runId } when string.IsNullOrWhiteSpace(runId) => (null, "The run has no runId."),
                _ => (input, null)
            };
        }

        /// <summary>
        /// Passes on the parts of an answer, and records and logs its failure, if any.
        /// </summary>
        /// <param name="updates">The parts of the answer.</param>
        /// <param name="failure">Receives the failure of the answer.</param>
        /// <param name="input">The <see cref="RunAgentInput"/> of the run.</param>
        /// <param name="logger">The <see cref="ILogger"/> that logs the failure.</param>
        /// <param name="cancellationToken">The cancellation asked by the client.</param>
        /// <returns>The parts of the answer.</returns>
        private static async IAsyncEnumerable<ChatResponseUpdate> RecordFailure(IAsyncEnumerable<ChatResponseUpdate> updates, StrongBox<Exception> failure, RunAgentInput input, ILogger logger, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await using var enumerator = updates.GetAsyncEnumerator(cancellationToken);

            while (await MoveNextAsync(enumerator, failure, input, logger, cancellationToken))
            {
                yield return enumerator.Current;
            }
        }

        /// <summary>
        /// Sets aside the MCP Apps of a part of an answer, which the AG-UI conversion does not know, until the results of their tools pass.
        /// </summary>
        /// <param name="update">The part of the answer.</param>
        /// <param name="apps">Receives the apps, by the identifier of their call.</param>
        /// <returns>A copy of the part without its apps, or the part itself when it has none.</returns>
        private static ChatResponseUpdate SetAppsAside(ChatResponseUpdate update, Dictionary<string, McpAppContent> apps)
        {
            var updateApps = update.Contents.OfType<McpAppContent>().ToList();

            if (updateApps.Count == 0)
            {
                return update;
            }

            updateApps.ForEach(app => apps[app.CallId] = app);

            var withoutApps = update.Clone();
            withoutApps.Contents = [.. update.Contents.Where(content => content is not McpAppContent)];

            return withoutApps;
        }

        /// <summary>
        /// Creates the <c>mcp-apps</c> activity of an MCP App, with the keys of <c>@ag-ui/mcp-apps-middleware</c>, so that the
        /// client shows the app with the input and the result of its tool.
        /// </summary>
        /// <param name="app">The app of the result of a tool.</param>
        /// <returns>The <see cref="ActivitySnapshotEvent"/>, which replaces any content of a previous one.</returns>
        private static ActivitySnapshotEvent ToActivity(McpAppContent app)
        {
            var content = new McpAppActivity(app.ResourceUri, app.ToolInput, JsonSerializer.SerializeToElement(app.Result, McpJsonUtilities.DefaultOptions), McpServerId);

            return new ActivitySnapshotEvent
            {
                MessageId = Guid.NewGuid().ToString(),
                ActivityType = McpAppsActivityType,
                Content = JsonSerializer.SerializeToElement(content, SerializerOptions),
                Replace = true
            };
        }

        /// <summary>
        /// The content of an <c>mcp-apps</c> activity.
        /// </summary>
        /// <param name="ResourceUri">The URI of the app.</param>
        /// <param name="ToolInput">The arguments of the call of the tool.</param>
        /// <param name="Result">The result of the tool, as the MCP server gave it: a <c>CallToolResult</c> in JSON.</param>
        /// <param name="ServerId">The identifier of the MCP server that the app calls.</param>
        private sealed record McpAppActivity(string ResourceUri, IDictionary<string, object> ToolInput, JsonElement Result, string ServerId);
    }
}
