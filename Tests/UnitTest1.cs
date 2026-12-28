namespace StockFlow.UnitTests;
public class BusinessRulesTests
{
    [Theory]
    [InlineData(12,-12,0)]
    [InlineData(2,5,7)]
    public void Adjustments(int units,int change,int expected)=>Assert.Equal(expected,StockRules.Adjust(units,change));
    [Fact] public void NoNegativeStock()=>Assert.ThrowsAny<Exception>(()=>StockRules.Adjust(3,-4));
    [Fact] public void CannotReturnTwice()=>Assert.ThrowsAny<Exception>(()=>StockRules.Refund(100,4,3,2));
    [Fact] public void RefundUsesOriginalRate()=>Assert.Equal(-50,StockRules.Refund(100,4,0,2));
}
