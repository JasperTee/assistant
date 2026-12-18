namespace Assistant.Domain.Authorization;

public enum RiskLevel
{
    Forbidden,
    Read,
    WriteSelf,
    External,
}
