#pragma warning disable MAAI001, MEAI001
using System.Text.Json;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;

namespace McpHub;

// 一个角色能看到哪些 Server 的哪些工具、能不能写。
public sealed record RolePolicy(
    string Role,
    HashSet<string> AllowedServers,
    bool ReadOnlyOnly = true,
    HashSet<string>? DeniedTools = null);

// Hub 里注册的一个 MCP Server：客户端 + 从 Server 真实拉到的工具清单。
public sealed class ServerEntry
{
    public required string Name { get; init; }
    public required McpClient Client { get; init; }
    public required IList<McpClientTool> Tools { get; init; }
}

public sealed record AuditLine(string Role, string Tool, bool Allowed, string Reason, string? Result);

// 车间智能体小底座里的 MCP 注册中心：
// 把多个只读 Server 收拢成一处注册、按角色发现、策略二次校验、调用可审计。
public sealed class McpRegistryHub
{
    private readonly Dictionary<string, ServerEntry> _servers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, RolePolicy> _roles = new(StringComparer.OrdinalIgnoreCase);
    public List<AuditLine> Audit { get; } = [];

    // 注册 Server：连上后 ListToolsAsync 拉真实工具清单，不靠手写清单。
    public async Task RegisterAsync(string name, McpClient client)
    {
        var tools = await client.ListToolsAsync();
        _servers[name] = new ServerEntry { Name = name, Client = client, Tools = tools };
    }

    public void DefineRole(RolePolicy policy) => _roles[policy.Role] = policy;

    public IReadOnlyList<ServerEntry> Servers => _servers.Values.ToList();

    // 发现：按角色策略过滤，给每个工具套一层策略闸门再交给模型。
    // 工具名统一限定为 {server}.{tool}，避免多个 Server 工具重名时模型调错。
    public IList<AITool> Discover(string role)
    {
        var policy = _roles[role];
        var result = new List<AITool>();
        foreach (var (serverName, entry) in _servers)
        {
            if (!policy.AllowedServers.Contains(serverName))
                continue;

            foreach (var tool in entry.Tools)
            {
                var destructive = tool.ProtocolTool.Annotations?.DestructiveHint == true
                    || tool.ProtocolTool.Annotations?.ReadOnlyHint == false;
                if (policy.ReadOnlyOnly && destructive)
                    continue;
                if (policy.DeniedTools?.Contains(tool.Name) == true)
                    continue;

                result.Add(new PolicyAIFunction(tool, $"{serverName}.{tool.Name}", this, role));
            }
        }
        return result;
    }

    // 策略二次校验 + 审计：不管工具是模型调的还是代码直调，都从这里过。
    public async Task<string> InvokeAsync(string role, string qualifiedName, AIFunctionArguments arguments)
    {
        var (serverName, toolName) = Split(qualifiedName);
        var policy = _roles[role];
        string? deny = null;

        if (!_servers.TryGetValue(serverName, out var entry) || policy.AllowedServers.Contains(serverName) == false)
            deny = $"角色「{role}」无权访问 Server「{serverName}」";
        else
        {
            var tool = entry.Tools.FirstOrDefault(t => t.Name == toolName);
            if (tool is null)
                deny = $"Server「{serverName}」没有工具「{toolName}」";
            else
            {
                var destructive = tool.ProtocolTool.Annotations?.DestructiveHint == true
                    || tool.ProtocolTool.Annotations?.ReadOnlyHint == false;
                if (policy.ReadOnlyOnly && destructive)
                    deny = $"角色「{role}」只读，禁止写工具「{qualifiedName}」";
                else if (policy.DeniedTools?.Contains(toolName) == true)
                    deny = $"策略明确禁用工具「{qualifiedName}」";
                else
                {
                    var raw = await tool.CallAsync(
                        arguments.ToDictionary(kv => kv.Key, kv => kv.Value));
                    var text = string.Join('\n', raw.Content
                        .OfType<ModelContextProtocol.Protocol.TextContentBlock>()
                        .Select(c => c.Text));
                    Audit.Add(new AuditLine(role, qualifiedName, true, "放行", text));
                    return text;
                }
            }
        }

        Audit.Add(new AuditLine(role, qualifiedName, false, deny!, null));
        return $"【策略拦截】{deny}";
    }

    private static (string Server, string Tool) Split(string qualifiedName)
    {
        var i = qualifiedName.IndexOf('.');
        return i < 0 ? ("", qualifiedName) : (qualifiedName[..i], qualifiedName[(i + 1)..]);
    }

    // 交给模型的每个工具都套这个闸门：模型看到的是原始 schema，真正执行时仍走 Hub 校验。
    private sealed class PolicyAIFunction(
        McpClientTool inner, string qualifiedName, McpRegistryHub hub, string role)
        : DelegatingAIFunction(inner)
    {
        public override string Name => qualifiedName;

        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments, CancellationToken cancellationToken)
            => await hub.InvokeAsync(role, qualifiedName, arguments);
    }
}
