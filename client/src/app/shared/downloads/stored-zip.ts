export interface ZipEntry { name: string; data: Uint8Array; }
const encoder = new TextEncoder();
const table = Array.from({length:256},(_,index)=>{
  let value=index;for(let bit=0;bit<8;bit++)value=(value>>>1)^((value&1)?0xedb88320:0);return value>>>0;
});
export function crc32(data: Uint8Array): number {
  let crc=0xffffffff;for(const value of data)crc=(crc>>>8)^table[(crc^value)&255];return (crc^0xffffffff)>>>0;
}
/** Small standards-based ZIP (stored entries); report PNGs are already compressed. */
export function storedZip(entries: readonly ZipEntry[],date = new Date()): Uint8Array {
  if(entries.length>65535)throw new Error('Too many report files.');
  const locals: Uint8Array[]=[];const directory: Uint8Array[]=[];let offset=0;
  const year=Math.max(1980,Math.min(2107,date.getUTCFullYear()));
  const dosDate=((year-1980)<<9)|((date.getUTCMonth()+1)<<5)|date.getUTCDate();
  const dosTime=(date.getUTCHours()<<11)|(date.getUTCMinutes()<<5)|Math.floor(date.getUTCSeconds()/2);
  const names=new Set<string>();
  for(const entry of entries){
    if(!/^[a-zA-Z0-9_.-]+$/.test(entry.name)||entry.name==='.'||entry.name==='..'||names.has(entry.name))throw new Error('Invalid report file name.');
    names.add(entry.name);const name=encoder.encode(entry.name);const size=entry.data.length;const crc=crc32(entry.data);
    const local=new Uint8Array(30+name.length);const l=new DataView(local.buffer);
    l.setUint32(0,0x04034b50,true);l.setUint16(4,20,true);l.setUint16(6,0x800,true);l.setUint16(10,dosTime,true);l.setUint16(12,dosDate,true);
    l.setUint32(14,crc,true);l.setUint32(18,size,true);l.setUint32(22,size,true);l.setUint16(26,name.length,true);local.set(name,30);
    const central=new Uint8Array(46+name.length);const d=new DataView(central.buffer);
    d.setUint32(0,0x02014b50,true);d.setUint16(4,20,true);d.setUint16(6,20,true);d.setUint16(8,0x800,true);d.setUint16(12,dosTime,true);d.setUint16(14,dosDate,true);
    d.setUint32(16,crc,true);d.setUint32(20,size,true);d.setUint32(24,size,true);d.setUint16(28,name.length,true);d.setUint32(42,offset,true);central.set(name,46);
    locals.push(local,entry.data);directory.push(central);offset+=local.length+size;
  }
  const directorySize=directory.reduce((total,value)=>total+value.length,0);
  const end=new Uint8Array(22);const e=new DataView(end.buffer);e.setUint32(0,0x06054b50,true);e.setUint16(8,entries.length,true);e.setUint16(10,entries.length,true);e.setUint32(12,directorySize,true);e.setUint32(16,offset,true);
  const output=new Uint8Array(offset+directorySize+end.length);let position=0;
  for(const part of [...locals,...directory,end]){output.set(part,position);position+=part.length;}
  return output;
}
