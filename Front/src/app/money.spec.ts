import {amountText,scaledAmount} from './money';
it('keeps exact decimals when adding order amounts',()=>{
 expect(amountText(scaledAmount('0.10000')+scaledAmount('0.2'))).toBe('$0.30');
 expect(amountText(scaledAmount('1234567890123456789.00001'))).toBe('$1,234,567,890,123,456,789.00');
 expect(amountText(scaledAmount('1.005'))).toBe('$1.01');
});
