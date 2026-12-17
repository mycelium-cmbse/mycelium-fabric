// ------------------------------------------------------------------------------------------------
//  <copyright file="HyphaAgent.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Hypha
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Runtime.CompilerServices;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Agents.AI;
    using Microsoft.Agents.AI.Compaction;
    using Microsoft.Extensions.AI;
    using Microsoft.Extensions.Caching.Memory;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    using ModelContextProtocol.Extensions.Apps;
    using ModelContextProtocol.Protocol;

    /// <summary>
    /// Hypha, the assistant of Bloom: a <see cref="ChatClientAgent"/> of the Microsoft Agent Framework, which calls the tools of
    /// Fabric until the LLM gives its answer, keeps one session per conversation in memory until the conversation has been idle
    /// for <see cref="HyphaOptions.ConversationIdleTimeout"/>, and has the LLM summarize the older messages of a conversation
    /// once it fills what <see cref="HyphaOptions.ReservedTokens"/> leaves of the context window. The instructions and the tools
    /// come first and stay the same from one answer to the next, so that the LLM server reads them once and keeps them in its
    /// cache: the context of an answer, and the instructions for a client that shows the apps, go with the message of the user.
    /// </summary>
    public sealed class HyphaAgent : IHyphaAgent, IDisposable
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="HyphaAgent"/> class.
        /// </summary>
        /// <param name="chatClient">The <see cref="IChatClient"/> of the LLM, which also writes the summaries.</param>
        /// <param name="toolbox">The <see cref="IFabricToolbox"/> that gives the tools of Fabric.</param>
        /// <param name="options">The <see cref="HyphaOptions"/>, checked at the start of the host.</param>
        /// <param name="loggerFactory">The <see cref="ILoggerFactory"/> of the agent.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is <c>null</c>.</exception>
        public HyphaAgent(IChatClient chatClient, IFabricToolbox toolbox, IOptions<HyphaOptions> options, ILoggerFactory loggerFactory)
        {
            ArgumentNullException.ThrowIfNull(chatClient);
            ArgumentNullException.ThrowIfNull(toolbox);
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(loggerFactory);

            this.Toolbox = toolbox;
            this.Options = options.Value;

            var conversationTokens = this.Options.ContextSize - this.Options.ReservedTokens;

            // A summary goes down to half of the limit: stopping just below it would summarize again at the next message.
            var summarization = new SummarizationCompactionStrategy(new SummaryChatClient(chatClient), CompactionTriggers.TokensExceed(conversationTokens), target: CompactionTriggers.TokensBelow(conversationTokens / 2));
            var compaction = new CompactionProvider(summarization, loggerFactory: loggerFactory);

            this.History = new InMemoryChatHistoryProvider();

            // The history is stored at the end of each answer: storing it after each call of the LLM would stop the compaction.
            this.Agent = new ChatClientAgent(chatClient, new ChatClientAgentOptions
            {
                Name = "Hypha",
                ChatOptions = new ChatOptions { Instructions = HyphaInstructions.System },
                ChatHistoryProvider = this.History,
                AIContextProviders = [compaction]
            }, loggerFactory);
        }

        /// <summary>
        /// Gets the agent that runs the LLM and the tools.
        /// </summary>
        private ChatClientAgent Agent { get; }

        /// <summary>
        /// Gets the conversations, by their identifier: a conversation leaves the memory once it has been idle for
        /// <see cref="HyphaOptions.ConversationIdleTimeout"/>, with no message and no reading of its history.
        /// </summary>
        private MemoryCache Conversations { get; } = new(new MemoryCacheOptions());

        /// <summary>
        /// Gets the history of the conversations that the agent gives to the LLM, kept in the sessions.
        /// </summary>
        private InMemoryChatHistoryProvider History { get; }

        /// <summary>
        /// Gets the <see cref="IFabricToolbox"/> that gives the tools of Fabric.
        /// </summary>
        private IFabricToolbox Toolbox { get; }

        /// <summary>
        /// Gets the <see cref="HyphaOptions"/>.
        /// </summary>
        private HyphaOptions Options { get; }

        /// <summary>
        /// Removes every conversation from the memory.
        /// </summary>
        public void Dispose() => this.Conversations.Dispose();

        /// <summary>
        /// Gets every message of a conversation, with the calls of tools and their results, even those already summarized for the LLM.
        /// </summary>
        /// <param name="threadId">The identifier of the conversation.</param>
        /// <returns>The messages in their order, or an empty list for a conversation that has none or that has left the memory.</returns>
        public IReadOnlyList<ChatMessage> GetHistory(string threadId) => !string.IsNullOrWhiteSpace(threadId) && this.Conversations.TryGetValue(threadId, out Conversation conversation) ? conversation.GetMessages() : [];

        /// <summary>
        /// Answers a message of a conversation, once the previous answer of the same conversation is over: the messages of a
        /// conversation wait for their turn, in their order. The answer fails when the LLM takes longer than
        /// <see cref="HyphaOptions.FirstResponseTimeout"/> to start writing, or then stays silent for longer than
        /// <see cref="HyphaOptions.SilenceTimeout"/>; the time spent waiting for the turn, or for a tool of Fabric, does not count.
        /// </summary>
        /// <param name="threadId">The identifier of the conversation, one per user and project.</param>
        /// <param name="message">The message of the user.</param>
        /// <param name="context">What the user works on, such as the project and the selected elements, for this answer only; <c>null</c> when none.</param>
        /// <param name="appCapability">
        /// The MCP Apps capability of the client, when it shows the apps, given to the Fabric MCP server for this answer; <c>null</c> when it does not.
        /// </param>
        /// <param name="cancellationToken">Cancels the answer, as when the user closes the stream or sends a message at once.</param>
        /// <returns>
        /// The parts of the answer as the LLM writes them, with the calls of tools and their results; for a client that shows
        /// the apps, the part that holds the result of a tool with an MCP App also holds its <see cref="McpAppContent"/>, and
        /// ends the answer (see <see cref="AppAnswerTool"/>).
        /// </returns>
        /// <exception cref="ArgumentException">Thrown when <paramref name="threadId"/> is <c>null</c> or blank.</exception>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="message"/> is <c>null</c>.</exception>
        /// <exception cref="TimeoutException">Thrown when the LLM has sent nothing in time.</exception>
        public IAsyncEnumerable<ChatResponseUpdate> RunAsync(string threadId, ChatMessage message, string context, McpUiClientCapabilities appCapability, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(threadId);
            ArgumentNullException.ThrowIfNull(message);

            return this.RunCheckedAsync(threadId, message, context, appCapability, cancellationToken);
        }

        /// <summary>
        /// Adds to a part of an answer, for a client that shows the apps, the MCP App of each result of a tool that has one. The
        /// part is copied, so that the app stays out of the answer kept in the conversation. Then lets go of the whole results,
        /// which only the apps need: the conversation keeps the text that the LLM read, not the data of the views.
        /// </summary>
        /// <param name="update">The part of the answer.</param>
        /// <param name="answer">The parts of the answer so far, which hold the calls of the tools.</param>
        /// <param name="appResourceUris">The URI of the app of each tool that has one, by the name of the tool.</param>
        /// <param name="showsApps">Whether the client shows the apps.</param>
        /// <returns>A copy of the part with the apps of its results, or the part itself when none of its results has an app.</returns>
        private static ChatResponseUpdate AddApps(ChatResponseUpdate update, IEnumerable<ChatResponseUpdate> answer, IReadOnlyDictionary<string, string> appResourceUris, bool showsApps)
        {
            // Most parts are pieces of text: only a part with results needs the calls of the answer.
            var results = update.Contents.OfType<FunctionResultContent>().ToList();

            if (results.Count == 0)
            {
                return update;
            }

            List<FunctionCallContent> calls = showsApps ? [.. answer.SelectMany(part => part.Contents).OfType<FunctionCallContent>()] : [];
            List<AIContent> apps = [.. results.Select(result => ToApp(result, calls, appResourceUris)).OfType<McpAppContent>()];

            foreach (var modelContent in results.Select(result => result.Result).OfType<TextContent>().Where(content => content.RawRepresentation is CallToolResult))
            {
                modelContent.RawRepresentation = null;
            }

            if (apps.Count == 0)
            {
                return update;
            }

            var withApps = update.Clone();
            withApps.Contents = [.. update.Contents, .. apps];

            return withApps;
        }

        /// <summary>
        /// Gives the MCP App of the result of a tool, with the input of its call.
        /// </summary>
        /// <param name="result">The result of the tool.</param>
        /// <param name="calls">The calls of the tools of the answer.</param>
        /// <param name="appResourceUris">The URI of the app of each tool that has one, by the name of the tool.</param>
        /// <returns>The <see cref="McpAppContent"/>, or <c>null</c> when the tool has no app or its call failed.</returns>
        private static McpAppContent ToApp(FunctionResultContent result, List<FunctionCallContent> calls, IReadOnlyDictionary<string, string> appResourceUris)
        {
            var call = calls.Find(candidate => candidate.CallId == result.CallId);

            // The McpAppTool of a tool with an app keeps the whole result as the raw representation of the text that the LLM reads.
            // A failed call has no data for the view: the chat shows its error.
            return call is not null && appResourceUris.TryGetValue(call.Name, out var resourceUri) && result.Result is AIContent { RawRepresentation: CallToolResult { IsError: not true } toolResult }
                ? new McpAppContent(result.CallId, resourceUri, call.Arguments, toolResult)
                : null;
        }

        /// <summary>
        /// Puts a note in front of a message of the user, for the LLM: the note goes with this message only.
        /// </summary>
        /// <param name="message">The message of the user.</param>
        /// <param name="note">The note, or <c>null</c> when none.</param>
        /// <returns>The message with the note, or the message itself when there is no note.</returns>
        private static ChatMessage WithNote(ChatMessage message, string note)
        {
            return string.IsNullOrWhiteSpace(note) ? message : new ChatMessage(ChatRole.User, [new TextContent($"{note}\n\n"), .. message.Contents]);
        }

        /// <summary>
        /// Answers a message of a conversation whose arguments <see cref="RunAsync"/> has checked.
        /// </summary>
        /// <param name="threadId">The identifier of the conversation, one per user and project.</param>
        /// <param name="message">The message of the user.</param>
        /// <param name="context">What the user works on, for this answer only; <c>null</c> when none.</param>
        /// <param name="appCapability">The MCP Apps capability of the client; <c>null</c> when it does not show the apps.</param>
        /// <param name="cancellationToken">Cancels the answer.</param>
        /// <returns>The parts of the answer as the LLM writes them, with the calls of tools, their results and their apps.</returns>
        /// <exception cref="TimeoutException">Thrown when the LLM has sent nothing in time.</exception>
        private async IAsyncEnumerable<ChatResponseUpdate> RunCheckedAsync(string threadId, ChatMessage message, string context, McpUiClientCapabilities appCapability, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var conversation = this.GetConversation(threadId);
            await conversation.Turn.WaitAsync(cancellationToken);
            var request = WithNote(message, context);
            var answer = new List<ChatResponseUpdate>();
            var runningCalls = new HashSet<string>();
            var isComplete = false;

            try
            {
                conversation.Session ??= await this.Agent.CreateSessionAsync(cancellationToken);

                await using var tools = await this.Toolbox.OpenAsync(appCapability, cancellationToken);
                using var silence = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

                // For a client that shows the apps, a view that shows a result ends the answer: the user goes on from the view. The
                // LLM learns it with the message, from the tools of the session that have an app, the same that end the answer.
                var answerTools = appCapability is null ? tools.Tools : AppAnswerTool.ForAnswer(tools.Tools, tools.AppResourceUris);
                request = appCapability is null ? request : WithNote(request, HyphaInstructions.ForApps(tools.AppResourceUris.Keys));
                var runOptions = new ChatClientAgentRunOptions(new ChatOptions { Tools = answerTools });
                await using var updates = this.Agent.RunStreamingAsync(request, conversation.Session, runOptions, silence.Token).GetAsyncEnumerator(silence.Token);

                while (await this.MoveNextAsync(updates, silence, answer.LastOrDefault(), runningCalls.Count > 0, cancellationToken))
                {
                    var update = updates.Current.AsChatResponseUpdate();
                    answer.Add(update);

                    // The agent framework gives the call of a tool before it runs the tool, and its result once the tool is over.
                    runningCalls.UnionWith(update.Contents.OfType<FunctionCallContent>().Select(call => call.CallId));
                    runningCalls.ExceptWith(update.Contents.OfType<FunctionResultContent>().Select(result => result.CallId));

                    // Each part of the answer counts as activity: a conversation does not leave the memory during a long answer.
                    this.Conversations.TryGetValue(threadId, out _);

                    // Only a client that shows the apps gets them.
                    yield return AddApps(update, answer, tools.AppResourceUris, appCapability is not null);
                }

                var missingResults = this.GiveMissingResults(conversation.Session, answer);

                if (missingResults is not null)
                {
                    answer.Add(missingResults);

                    yield return missingResults;
                }

                isComplete = true;
            }
            finally
            {
                if (!isComplete && conversation.Session is not null)
                {
                    this.RecordStoppedAnswer(conversation.Session, request, answer);
                }

                conversation.Record(message, answer);
                conversation.Turn.Release();
            }
        }

        /// <summary>
        /// Gets the conversation of an identifier, created at its first message.
        /// </summary>
        /// <param name="threadId">The identifier of the conversation.</param>
        /// <returns>The conversation.</returns>
        private Conversation GetConversation(string threadId)
        {
            // Two first messages of a conversation at once must get the same conversation, so that the second waits for its turn.
            lock (this.Conversations)
            {
                return this.Conversations.GetOrCreate(threadId, entry =>
                {
                    entry.SlidingExpiration = this.Options.ConversationIdleTimeout;

                    return new Conversation();
                });
            }
        }

        /// <summary>
        /// Waits for the next part of an answer: for <see cref="HyphaOptions.FirstResponseTimeout"/> at most until the LLM starts
        /// writing, for <see cref="HyphaOptions.SilenceTimeout"/> at most once it writes, and without limit while a tool runs.
        /// </summary>
        /// <param name="updates">The parts of the answer.</param>
        /// <param name="silence">Cancels the answer once the LLM has been silent for too long.</param>
        /// <param name="lastPart">The last part that came, or <c>null</c> at the start of the answer.</param>
        /// <param name="isToolRunning">Whether a tool has been called and has not given its result yet.</param>
        /// <param name="cancellationToken">The cancellation asked by the caller.</param>
        /// <returns><c>true</c> when a part has come, <c>false</c> at the end of the answer.</returns>
        /// <exception cref="TimeoutException">Thrown when no part has come in time.</exception>
        private async Task<bool> MoveNextAsync(IAsyncEnumerator<AgentResponseUpdate> updates, CancellationTokenSource silence, ChatResponseUpdate lastPart, bool isToolRunning, CancellationToken cancellationToken)
        {
            var timeout = lastPart switch
            {
                _ when isToolRunning => Timeout.InfiniteTimeSpan,
                null => this.Options.FirstResponseTimeout,
                _ when lastPart.Contents.OfType<FunctionResultContent>().Any() => this.Options.FirstResponseTimeout,
                _ => this.Options.SilenceTimeout
            };

            silence.CancelAfter(timeout);

            try
            {
                return await updates.MoveNextAsync();
            }
            catch (OperationCanceledException exception) when (silence.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"The LLM sent nothing for {timeout.TotalSeconds} s.", exception);
            }
        }

        /// <summary>
        /// Gives their result to the calls of a whole answer that have none, in the history that the LLM reads, which the agent has
        /// stored. A view ends the answer after the last call of its round that runs a tool (see <see cref="AppAnswerTool"/>): the
        /// calls of tools that do not exist, after it in the round, then miss the result that the agent framework gives them, and
        /// the API of the LLM demands a result for each call.
        /// </summary>
        /// <param name="session">The session of the conversation.</param>
        /// <param name="answer">The parts of the answer.</param>
        /// <returns>The part of the answer that holds the results, or <c>null</c> when each call has its result.</returns>
        private ChatResponseUpdate GiveMissingResults(AgentSession session, IEnumerable<ChatResponseUpdate> answer)
        {
            var contents = answer.SelectMany(update => update.Contents).ToList();
            var resultIds = contents.OfType<FunctionResultContent>().Select(result => result.CallId).ToHashSet();
            var callsWithoutResult = contents.OfType<FunctionCallContent>().Where(call => !resultIds.Contains(call.CallId));

            // The result that the agent framework gives to the call of a tool that does not exist.
            List<AIContent> results = [.. callsWithoutResult.Select(call => new FunctionResultContent(call.CallId, $"Error: Requested function \"{call.Name}\" not found."))];

            if (results.Count == 0)
            {
                return null;
            }

            this.History.SetMessages(session, [.. this.History.GetMessages(session), new ChatMessage(ChatRole.Tool, results)]);

            return new ChatResponseUpdate(ChatRole.Tool, results) { MessageId = Guid.CreateVersion7().ToString() };
        }

        /// <summary>
        /// Adds to the history that the LLM reads a message whose answer has stopped before its end, cancelled or failed, with
        /// the tools that the answer had already called: they may have changed the model. A tool stopped before its result
        /// may have run all the same, as <c>apply_changes</c>, which the server does not stop half-way.
        /// </summary>
        /// <param name="session">The session of the conversation.</param>
        /// <param name="message">The message of the user.</param>
        /// <param name="answer">The parts of the answer that came.</param>
        private void RecordStoppedAnswer(AgentSession session, ChatMessage message, IEnumerable<ChatResponseUpdate> answer)
        {
            var contents = answer.SelectMany(update => update.Contents).ToList();
            var resultIds = contents.OfType<FunctionResultContent>().Select(result => result.CallId).ToHashSet();
            var calls = contents.OfType<FunctionCallContent>().ToList();
            var calledTools = string.Join(", ", calls.Where(call => resultIds.Contains(call.CallId)).Select(call => call.Name));
            var stoppedTools = string.Join(", ", calls.Where(call => !resultIds.Contains(call.CallId)).Select(call => call.Name));

            var note = (calledTools.Length, stoppedTools.Length) switch
            {
                (0, 0) => "(This answer stopped before its end, before any tool was called.)",
                (_, 0) => $"(This answer stopped before its end, after calling: {calledTools}.)",
                (0, _) => $"(This answer stopped before its end, while calling: {stoppedTools}, whose result never came: it may have run.)",
                _ => $"(This answer stopped before its end, after calling: {calledTools}, and while calling: {stoppedTools}, whose result never came: it may have run.)"
            };

            // A failed answer may already have stored its message: it is not added twice.
            var stored = this.History.GetMessages(session);
            List<ChatMessage> history = stored.Contains(message) ? [.. stored, new ChatMessage(ChatRole.Assistant, note)] : [.. stored, message, new ChatMessage(ChatRole.Assistant, note)];

            this.History.SetMessages(session, history);
        }

        /// <summary>
        /// A conversation: its session with the agent, the turn that its messages wait for, and every message it has had.
        /// </summary>
        private sealed class Conversation
        {
            /// <summary>
            /// Every message of the conversation, kept apart from the session, whose history the summaries shorten.
            /// </summary>
            private readonly List<ChatMessage> messages = [];

            /// <summary>
            /// Gets the turn of the conversation: one answer at a time.
            /// </summary>
            public SemaphoreSlim Turn { get; } = new(1, 1);

            /// <summary>
            /// Gets or sets the session of the conversation with the agent, created with its first answer.
            /// </summary>
            public AgentSession Session { get; set; }

            /// <summary>
            /// Gets a copy of every message of the conversation.
            /// </summary>
            /// <returns>The messages in their order.</returns>
            public IReadOnlyList<ChatMessage> GetMessages()
            {
                lock (this.messages)
                {
                    return [.. this.messages];
                }
            }

            /// <summary>
            /// Adds a message of the user and its answer, even partial, to the conversation.
            /// </summary>
            /// <param name="message">The message of the user.</param>
            /// <param name="answer">The parts of the answer that came.</param>
            public void Record(ChatMessage message, IEnumerable<ChatResponseUpdate> answer)
            {
                var response = answer.ToChatResponse();

                lock (this.messages)
                {
                    this.messages.Add(message);
                    this.messages.AddRange(response.Messages);
                }
            }
        }

        /// <summary>
        /// The LLM that writes the summaries. A cancelled summary fails with an <see cref="InvalidOperationException"/>: on an
        /// <see cref="OperationCanceledException"/>, the agent framework would drop the messages to summarize.
        /// </summary>
        /// <param name="chatClient">The <see cref="IChatClient"/> of the LLM.</param>
        private sealed class SummaryChatClient(IChatClient chatClient) : DelegatingChatClient(chatClient)
        {
            /// <summary>
            /// Writes a summary.
            /// </summary>
            /// <param name="messages">The messages to summarize, after the instructions of the summary.</param>
            /// <param name="options">The options of the call, or <c>null</c>.</param>
            /// <param name="cancellationToken">Cancels the summary.</param>
            /// <returns>The summary.</returns>
            /// <exception cref="InvalidOperationException">Thrown when the summary is cancelled.</exception>
            public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions options = null, CancellationToken cancellationToken = default)
            {
                try
                {
                    return await base.GetResponseAsync(messages, options, cancellationToken);
                }
                catch (OperationCanceledException exception)
                {
                    throw new InvalidOperationException("The summary of the conversation was cancelled.", exception);
                }
            }
        }
    }
}
