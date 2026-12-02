import { mkdirSync, writeFileSync } from "node:fs";
import { resolve, join } from "node:path";
import { createHash } from "node:crypto";
import { inflateSync } from "node:zlib";
export function decode(buffer) {
 if(!Buffer.isBuffer(buffer)||buffer.length>4*1024*1024||!buffer.subarray(0,8).equals(Buffer.from([137,80,78,71,13,10,26,10])))throw Error("png-format");
 const width=buffer.readUInt32BE(16),height=buffer.readUInt32BE(20);
 if(!width||!height||width>2048||height>2048||width*height>1024*1024||buffer[24]!==8||buffer[25]!==6||buffer[28]!==0)throw Error("png-layout");
 const chunks=[];let ended=false;
 for(let offset=8;offset<buffer.length;){if(offset+12>buffer.length)throw Error("png-truncated");const n=buffer.readUInt32BE(offset);if(n>buffer.length-offset-12)throw Error("png-chunk");const tag=buffer.toString("ascii",offset+4,offset+8);if(tag==="IDAT")chunks.push(buffer.subarray(offset+8,offset+8+n));offset+=n+12;if(tag==="IEND"){if(n!==0||offset!==buffer.length)throw Error("png-end");ended=true;break;}}
 if(!ended)throw Error("png-no-end");
 const bytes=inflateSync(Buffer.concat(chunks),{maxOutputLength:(width*4+1)*height});if(bytes.length!==(width*4+1)*height)throw Error("png-size");
 const rgba=Buffer.alloc(width*height*4);for(let y=0;y<height;y++){const row=y*(width*4+1);if(bytes[row]!==0)throw Error("png-filter");bytes.copy(rgba,y*width*4,row+1,row+1+width*4);}
 return {width,height,rgba,rgbaSha256:createHash("sha256").update(rgba).digest("hex")};
}
export function capture(buffer,index,elapsedMs,directory=process.env.LUMYTE_COMPARE_CAPTURE_DIR){
 if(!directory)return;
 if(!Number.isInteger(index)||index<1||index>100||!Number.isFinite(elapsedMs)||elapsedMs<0)throw Error("capture-bound");
 const root=resolve(directory);mkdirSync(root,{recursive:true});const data=decode(buffer);const name=String(index).padStart(3,"0");
 writeFileSync(join(root,name+".png"),buffer,{flag:"wx"});writeFileSync(join(root,name+".json"),JSON.stringify({index,elapsedMs,width:data.width,height:data.height,rgbaSha256:data.rgbaSha256})+"\n",{flag:"wx"});
}
