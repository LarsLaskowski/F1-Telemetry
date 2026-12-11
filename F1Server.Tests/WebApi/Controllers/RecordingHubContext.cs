using System.Collections.Concurrent;

using F1Server.WebApi.Hubs;

using Microsoft.AspNetCore.SignalR;

namespace F1Server.Tests.WebApi.Controllers;

/// <summary>
/// SignalR hub context recording every message sent to its clients to test the broadcasts of the controllers
/// </summary>
internal sealed class RecordingHubContext : IHubContext<LiveSessionHub>, IHubClients, IHubCallerClients, ISingleClientProxy, IGroupManager, IDisposable
{
    #region Fields

    /// <summary>
    /// Names of the sent hub methods with their arguments
    /// </summary>
    private readonly ConcurrentQueue<(string Method, object?[] Arguments)> _messages = new();

    /// <summary>
    /// Sent messages with their recipient, for the lookups by recipient
    /// </summary>
    private readonly ConcurrentQueue<(string Method, string Recipient, object?[] Arguments)> _addressedMessages = new();

    /// <summary>
    /// Recipients of the sent messages, parallel to the messages: <c>caller</c>, <c>client:{id}</c>, <c>group:{name}</c>, <c>others</c>,
    /// <c>others-in-group:{name}</c>, <c>all</c> or <c>unrecorded</c>
    /// </summary>
    private readonly ConcurrentQueue<(string Method, string Recipient)> _recipients = new();

    /// <summary>
    /// Signaled whenever a message was sent
    /// </summary>
    private readonly AutoResetEvent _messageSent = new(false);

    /// <summary>
    /// Changes of the group memberships, in the order they were made
    /// </summary>
    private readonly ConcurrentQueue<(string ConnectionId, string GroupName, bool IsAdded)> _groupChanges = new();

    /// <summary>
    /// Results of the sends addressed to a connection, by connection id
    /// </summary>
    private readonly ConcurrentDictionary<string, Task> _sendResults = new();

    /// <summary>
    /// Recipient the next message is addressed to
    /// </summary>
    private string _currentRecipient = "all";

    /// <summary>
    /// Connection the next message is addressed to, <see langword="null"/> if it is not addressed to a single connection
    /// </summary>
    private string? _currentConnectionId;

    #endregion // Fields

    #region Properties

    /// <summary>
    /// Name of the group the last message was addressed to, <see langword="null"/> if no group was addressed yet
    /// </summary>
    public string? LastGroupName { get; private set; }

    /// <summary>
    /// Changes of the group memberships, in the order they were made
    /// </summary>
    public IReadOnlyCollection<(string ConnectionId, string GroupName, bool IsAdded)> GroupChanges => _groupChanges;

    #endregion // Properties

    #region Methods

    /// <summary>
    /// Waits until a message of the given hub method was sent
    /// </summary>
    /// <param name="method">Name of the hub method</param>
    /// <param name="timeout">Maximum waiting time in milliseconds</param>
    /// <returns>Arguments of the first sent message of the hub method, or null if none was sent within the timeout</returns>
    public object?[]? WaitForMessage(string method, int timeout)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeout);

        object?[]? arguments = null;

        while (arguments is null && DateTime.UtcNow < deadline)
        {
            arguments = _messages.FirstOrDefault(m => m.Method == method).Arguments;

            if (arguments is null)
            {
                _messageSent.WaitOne(TimeSpan.FromMilliseconds(100));
            }
        }

        return arguments;
    }

    /// <summary>
    /// Counts the sent messages of the given hub method
    /// </summary>
    /// <param name="method">Name of the hub method</param>
    /// <returns>Number of sent messages</returns>
    public int CountMessages(string method)
    {
        return _messages.Count(m => m.Method == method);
    }

    /// <summary>
    /// Gets the arguments of every sent message of the given hub method, in the order they were sent
    /// </summary>
    /// <param name="method">Name of the hub method</param>
    /// <returns>Arguments per sent message</returns>
    public IReadOnlyList<object?[]> GetArguments(string method)
    {
        return [
                   .. _messages.Where(m => m.Method == method)
                               .Select(m => m.Arguments)
               ];
    }

    /// <summary>
    /// Gets the arguments of every sent message of the given hub method addressed to the given recipient, in the order they were sent
    /// </summary>
    /// <param name="method">Name of the hub method</param>
    /// <param name="recipient">Recipient, for example <c>client:{id}</c></param>
    /// <returns>Arguments per sent message</returns>
    public IReadOnlyList<object?[]> GetArguments(string method, string recipient)
    {
        return [
                   .. _addressedMessages.Where(m => m.Method == method && m.Recipient == recipient)
                                        .Select(m => m.Arguments)
               ];
    }

    /// <summary>
    /// Gets the recipient of every sent message of the given hub method, in the order they were sent: <c>caller</c>,
    /// <c>client:{id}</c>, <c>group:{name}</c>, <c>others</c>, <c>others-in-group:{name}</c>, <c>all</c> or <c>unrecorded</c>
    /// </summary>
    /// <param name="method">Name of the hub method</param>
    /// <returns>Recipient per sent message</returns>
    public IReadOnlyList<string> GetRecipients(string method)
    {
        return [
                   .. _recipients.Where(m => m.Method == method)
                                 .Select(m => m.Recipient)
               ];
    }

    /// <summary>
    /// Makes the sends addressed to the given connection return the given task, all other sends complete at once
    /// </summary>
    /// <param name="connectionId">Id of the connection</param>
    /// <param name="result">Task the sends to the connection return</param>
    public void SetSendResult(string connectionId, Task result)
    {
        _sendResults[connectionId] = result;
    }

    /// <summary>
    /// Waits until the given number of messages of the hub method was sent to the recipient
    /// </summary>
    /// <param name="method">Name of the hub method</param>
    /// <param name="recipient">Recipient, for example <c>client:{id}</c></param>
    /// <param name="count">Number of messages to wait for</param>
    /// <param name="timeout">Maximum waiting time in milliseconds</param>
    /// <returns>Arguments per message sent to the recipient, fewer than <paramref name="count"/> if the timeout elapsed</returns>
    public IReadOnlyList<object?[]> WaitForMessages(string method, string recipient, int count, int timeout)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeout);
        var messages = GetArguments(method, recipient);

        while (messages.Count < count && DateTime.UtcNow < deadline)
        {
            _messageSent.WaitOne(TimeSpan.FromMilliseconds(100));
            messages = GetArguments(method, recipient);
        }

        return messages;
    }

    #endregion // Methods

    #region IHubContext

    /// <inheritdoc/>
    IHubClients IHubContext<LiveSessionHub>.Clients => this;

    /// <inheritdoc/>
    IGroupManager IHubContext<LiveSessionHub>.Groups => this;

    #endregion // IHubContext

    #region IHubClients

    /// <inheritdoc/>
    public IClientProxy All
    {
        get
        {
            _currentRecipient = "all";

            return this;
        }
    }

    /// <inheritdoc/>
    public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds)
    {
        _currentRecipient = "unrecorded";

        return this;
    }

    /// <inheritdoc/>
    public IClientProxy Client(string connectionId)
    {
        _currentRecipient = $"client:{connectionId}";
        _currentConnectionId = connectionId;

        return this;
    }

    /// <inheritdoc/>
    public IClientProxy Clients(IReadOnlyList<string> connectionIds)
    {
        _currentRecipient = "unrecorded";

        return this;
    }

    /// <inheritdoc/>
    public IClientProxy Group(string groupName)
    {
        LastGroupName = groupName;
        _currentRecipient = $"group:{groupName}";

        return this;
    }

    /// <inheritdoc/>
    public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds)
    {
        _currentRecipient = "unrecorded";

        return this;
    }

    /// <inheritdoc/>
    public IClientProxy Groups(IReadOnlyList<string> groupNames)
    {
        _currentRecipient = "unrecorded";

        return this;
    }

    /// <inheritdoc/>
    public IClientProxy User(string userId)
    {
        _currentRecipient = "unrecorded";

        return this;
    }

    /// <inheritdoc/>
    public IClientProxy Users(IReadOnlyList<string> userIds)
    {
        _currentRecipient = "unrecorded";

        return this;
    }

    #endregion // IHubClients

    #region IHubCallerClients

    /// <inheritdoc/>
    ISingleClientProxy IHubCallerClients.Caller
    {
        get
        {
            _currentRecipient = "caller";

            return this;
        }
    }

    /// <inheritdoc/>
    IClientProxy IHubCallerClients<IClientProxy>.Caller
    {
        get
        {
            _currentRecipient = "caller";

            return this;
        }
    }

    /// <inheritdoc/>
    public IClientProxy Others
    {
        get
        {
            _currentRecipient = "others";

            return this;
        }
    }

    /// <inheritdoc/>
    public IClientProxy OthersInGroup(string groupName)
    {
        _currentRecipient = $"others-in-group:{groupName}";

        return this;
    }

    #endregion // IHubCallerClients

    #region ISingleClientProxy

    /// <inheritdoc/>
    public Task<T> InvokeCoreAsync<T>(string method, object?[] args, CancellationToken cancellationToken)
    {
        throw new NotSupportedException("The test double does not support client results.");
    }

    #endregion // ISingleClientProxy

    #region IClientProxy

    /// <inheritdoc/>
    public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
    {
        _messages.Enqueue((method, args));
        _recipients.Enqueue((method, _currentRecipient));
        _addressedMessages.Enqueue((method, _currentRecipient, args));

        var result = Task.CompletedTask;

        if (_currentConnectionId is not null && _sendResults.TryGetValue(_currentConnectionId, out var configured))
        {
            result = configured;
        }

        _currentConnectionId = null;
        _messageSent.Set();

        return result;
    }

    #endregion // IClientProxy

    #region IGroupManager

    /// <inheritdoc/>
    public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
    {
        _groupChanges.Enqueue((connectionId, groupName, true));

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
    {
        _groupChanges.Enqueue((connectionId, groupName, false));

        return Task.CompletedTask;
    }

    #endregion // IGroupManager

    #region IDisposable

    /// <inheritdoc/>
    public void Dispose()
    {
        _messageSent.Dispose();
    }

    #endregion // IDisposable
}