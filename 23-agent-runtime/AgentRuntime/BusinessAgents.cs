using System.ComponentModel;
using Microsoft.Extensions.AI;

namespace AgentRuntime;

/// <summary>业务侧：只声明每个智能体是谁、能调什么工具，不含任何运行时/中间件代码。</summary>
public static class BusinessAgents
{
    public static int SubmitCount;

    public static IReadOnlyList<AgentSpec> All =>
    [
        new("ticket", "工单助手",
            "你是售后工单助手。用户查工单就调 query_ticket；用户要求提交工单到 ERP 就调 submit_workorder。",
            [
                AIFunctionFactory.Create(
                    (Func<string, string>)QueryTicket,
                    name: "query_ticket",
                    description: "按工单号查询工单摘要（只读）"),
                AIFunctionFactory.Create(
                    (Func<string, string>)SubmitWorkOrder,
                    name: "submit_workorder",
                    description: "把工单提交到 ERP，会写入生产库（敏感，需人工审批）"),
            ],
            ApprovalTools: new HashSet<string> { "submit_workorder" }),

        new("spare", "备件助手",
            "你是备件库存助手。用户问备件库存就调 check_stock。",
            [
                AIFunctionFactory.Create(
                    (Func<string, string>)CheckStock,
                    name: "check_stock",
                    description: "按备件号查询库存数量（只读）"),
            ]),

        new("diag", "排障助手",
            "你是设备排障助手。用户给出故障码就调 lookup_fault_code 查处理建议。",
            [
                AIFunctionFactory.Create(
                    (Func<string, string>)LookupFaultCode,
                    name: "lookup_fault_code",
                    description: "按故障码查排障建议（只读）"),
            ]),
    ];

    [Description("按工单号查询工单摘要")]
    static string QueryTicket(string ticketId) =>
        $"{ticketId}：EQ-1001 空压机，排气温度过高，状态=待确认，负责人=张工。";

    [Description("把工单提交到 ERP")]
    static string SubmitWorkOrder(string ticketId)
    {
        SubmitCount++;
        return $"{ticketId} 已提交 ERP。";
    }

    [Description("按备件号查询库存")]
    static string CheckStock(string partNo) =>
        $"{partNo}（空压机滤芯）库存 42 件，位于二号库 A-03。";

    [Description("按故障码查排障建议")]
    static string LookupFaultCode(string code) =>
        $"{code}：先检查冷却器堵塞与风扇，再核对润滑油量。";
}
