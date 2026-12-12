namespace Cade.Application.Delivery;

public sealed record SecretNeedle(string Label, string Text)
{
    public override string ToString() => Label;
}
