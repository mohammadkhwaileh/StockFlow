public static class StockRules
{
    public static int Adjust(int current, int delta)
    {
        var next = checked(current + delta);
        Access.Require(next >= 0, "Insufficient stock here.");
        return next;
    }
    public static int Refund(int invoiceTotal, int originalUnits, int returned, int requested)
    {
        Access.Require(requested > 0 && returned + requested <= originalUnits, "Too many units returned.");
        return -(invoiceTotal / originalUnits) * requested;
    }
}
