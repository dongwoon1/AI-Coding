// Quantities have three decimal places and unit prices have two.
export function scaledAmount(value:string):bigint {
 const [whole,parts='']=value.split('.');
 return BigInt(whole)*100000n+BigInt(parts.padEnd(5,'0'));
}
export function amountText(scaled:bigint):string {
 // Round the final amount to cents after summing at full precision.
 const cents=(scaled+500n)/1000n;
 return '$'+(cents/100n).toLocaleString('en-US')+'.'+String(cents%100n).padStart(2,'0');
}
