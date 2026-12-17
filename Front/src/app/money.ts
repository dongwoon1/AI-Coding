// Quantities have three decimal places and unit prices have two.
export function scaledAmount(value:string):bigint {
 const [whole,parts='']=value.split('.');
 return BigInt(whole)*100000n+BigInt(parts.padEnd(5,'0'));
}
export function amountText(scaled:bigint):string {
 const fraction=(scaled%100000n).toString().padStart(5,'0').replace(/0+$/,'');
 return (scaled/100000n).toLocaleString('ja-JP')+(fraction?'.'+fraction:'');
}
