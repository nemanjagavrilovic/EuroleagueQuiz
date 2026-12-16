// SignalR JSON v1 over direct WebSockets. HTTP owns durable match commands.
export function connectDuel(base:string,accessToken:()=>string,id:string,onChange:()=>void,onStatus:(connected:boolean)=>void,prepare?:()=>Promise<void>):()=>void {
  let stopped=false;let socket:WebSocket|undefined;let retry:ReturnType<typeof setTimeout>|undefined;
  let heartbeat:ReturnType<typeof setInterval>|undefined;let watchdog:ReturnType<typeof setTimeout>|undefined;
  const open=async()=>{
   if(stopped)return;
   if(prepare){try{await prepare();}catch{onStatus(false);if(!stopped)retry=setTimeout(open,3000);return;}}
   if(stopped)return;
   const url=new URL(base+'/duels/live',location.origin);url.protocol=url.protocol==='https:'?'wss:':'ws:';
   url.searchParams.set('access_token',accessToken());
   const current=new WebSocket(url);socket=current;let buffer='';let handshake=false;let received=Date.now();
   watchdog=setTimeout(()=>current.close(),12000);
   current.onopen=()=>current.send(JSON.stringify({protocol:'json',version:1})+'\x1e');
   current.onmessage=event=>{
    if(stopped)return;
    received=Date.now();buffer+=String(event.data);const parts=buffer.split('\x1e');buffer=parts.pop()??'';
    for(const part of parts){if(!part)continue;let msg:any;try{msg=JSON.parse(part);}catch{current.close();return;}
     if(!handshake){if(msg.error){current.close();return;}handshake=true;
      current.send(JSON.stringify({type:1,invocationId:'subscribe',target:'Subscribe',arguments:[id]})+'\x1e');
     }else if(msg.type===3&&msg.invocationId==='subscribe'){
      if(msg.error){current.close();return;}clearTimeout(watchdog);onStatus(true);onChange();
      heartbeat=setInterval(()=>{if(Date.now()-received>15000)current.close();else if(current.readyState===WebSocket.OPEN)current.send('{"type":6}\x1e');},5000);
     }else if(msg.type===1&&msg.target==='Changed')onChange();else if(msg.type===7)current.close();
    }
   };
   current.onerror=()=>current.close();
   current.onclose=()=>{onStatus(false);clearInterval(heartbeat);clearTimeout(watchdog);if(!stopped)retry=setTimeout(open,2000);};
  };
  open();return()=>{stopped=true;clearTimeout(retry);clearTimeout(watchdog);clearInterval(heartbeat);socket?.close();};
}
