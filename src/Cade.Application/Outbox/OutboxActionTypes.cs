namespace Cade.Application.Outbox;

public static class OutboxActionTypes
{
    extension(OutboxActionType type)
    {
        public string KeyName => OutboxActionTypeNames.Name(type);
    }
}
