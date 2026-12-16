namespace FinSight.Modules.Finance.Services.Import.Statements;

/// <summary>Reads the transaction lines of one bank's PDF statement. Add a class to support another bank.</summary>
internal interface IBankStatementReader
{
    string BankName { get; }

    bool CanRead(StatementText statement);

    IReadOnlyList<StatementRow> Read(StatementText statement);

    /// <summary>The last four digits of the card the statement is for, so the screen can pick the matching card.</summary>
    string? CardLastFour(StatementText statement);
}
