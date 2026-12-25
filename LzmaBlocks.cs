using System.IO;
using System.Runtime.CompilerServices;
namespace MysteriousGateway;

// Inno Setup LZMA2 payloads and bounded LZMA1 metadata.
sealed class LzmaBlocks(Stream input)
{
    const int Mask=(1<<27)-1;
    readonly byte[] window=new byte[Mask+1], packed=new byte[65536], chunk=new byte[1<<21];
    readonly int[] probs=new int[32768];
    const int Match=0,Rep=192,G0=204,G1=216,G2=228,Short=240,Slot=432,Dist=688,Align=816,Len=832,RepLen=1346,Lit=1860;
    int pos,state,d0,d1,d2,d3,lc,lpMask,pbMask,at,end,read,left;
    uint range,code;
    int Next(){int b=input.ReadByte();return b>=0?b:throw new EndOfStreamException();}
    int Pair()=>Next()*256+Next();
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void Normalize(){
        if(range<0x1000000){
            if(at>=end)throw new InvalidDataException("LZMA2: koniec bloku.");
            range<<=8;code=code<<8|packed[at++];
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    int Bit(int index){
        Normalize();
        ref int p=ref probs[index];
        uint bound=(range>>11)*(uint)p;
        if(code<bound){range=bound;p+=(2048-p)>>5;return 0;}
        range-=bound;code-=bound;p-=p>>5;return 1;
    }
    int Tree(int offset,int bits){
        int n=1;
        for(int i=0;i<bits;i++)n=n*2+Bit(offset+n);
        return n-(1<<bits);
    }
    int Reverse(int offset,int bits){
        int n=1,value=0;
        for(int i=0;i<bits;i++){int b=Bit(offset+n);n=n*2+b;value|=b<<i;}
        return value;
    }
    int Length(int start,int ps){
        if(Bit(start)==0)return 2+Tree(start+2+8*ps,3);
        if(Bit(start+1)==0)return 10+Tree(start+130+8*ps,3);
        return 18+Tree(start+258,8);
    }
    int Distance(int length){
        int slot=Tree(Slot+64*Math.Min(length-2,3),6);
        if(slot<4)return slot;
        int n=(slot>>1)-1;
        int d=(2+(slot&1))<<n;
        if(slot<14)return d+Reverse(Dist+d-slot-1,n);
        for(int i=n-1;i>=4;i--){
            Normalize();range>>=1;
            if(code>=range){code-=range;d|=1<<i;}
        }
        return d+Reverse(Align,4);
    }
    public byte[] Metadata(byte[] buf){
        if(buf.Length<10||buf.Length>65536||buf[0]!=93)throw new InvalidDataException();
        lc=3;lpMask=0;pbMask=3;pos=state=d0=d1=d2=d3=0;
        Array.Fill(probs,1024);buf.CopyTo(packed,0);
        end=buf.Length;at=10;range=uint.MaxValue;code=0;
        for(int i=6;i<10;i++)code=code<<8|packed[i];
        Decode(chunk.Length,true);
        if(d0!=-1)throw new InvalidDataException();
        return chunk[..pos];
    }
    void Decode(int size,bool metadata=false){
        int start=pos;
        while(pos-start<size){
            int ps=pos&pbMask,idx=state*16+ps;
            if(Bit(Match+idx)==0){
                int previous=pos==0?0:window[(pos-1)&Mask];
                int ctx=Lit+768*(((pos&lpMask)<<lc)+(previous>>(8-lc)));
                int sym=1;
                if(state>=7){
                    int matched=window[(pos-d0-1)&Mask];
                    while(sym<256){
                        int expected=(matched>>7)&1;matched<<=1;
                        int b=Bit(ctx+256+expected*256+sym);
                        sym=sym*2+b;if(b!=expected)break;
                    }
                }
                while(sym<256)sym=sym*2+Bit(ctx+sym);
                window[pos&Mask]=chunk[pos-start]=(byte)sym;pos++;
                state=state<4?0:state<10?state-3:state-6;
                continue;
            }
            int length;
            if(Bit(Rep+state)==0){
                length=Length(Len,ps);
                d3=d2;d2=d1;d1=d0;d0=Distance(length);if(metadata && d0==-1)return;
                state=state<7?7:10;
            }else{
                bool one=false;
                if(Bit(G0+state)==0)one=Bit(Short+idx)==0;
                else{
                    int d;
                    if(Bit(G1+state)==0)d=d1;
                    else{
                        if(Bit(G2+state)==0)d=d2;
                        else{d=d3;d3=d2;}
                        d2=d1;
                    }
                    d1=d0;d0=d;
                }
                length=one?1:Length(RepLen,ps);
                state=one?(state<7?9:11):(state<7?8:11);
            }
            if(d0<0||d0>=pos||d0>Mask||pos-start+length>size)throw new InvalidDataException($"LZMA2: odległość {d0} w pozycji {pos}");
            for(int j=0;j<length;j++){
                window[pos&Mask]=chunk[pos-start]=window[(pos-d0-1)&Mask];pos++;
            }
        }
    }
    void Block(){
        int control=Next();
        if(control==0)throw new EndOfStreamException();
        if(control>=224||control==1)pos=0;
        read=0;left=Pair()+1;
        if(control<=2){
            input.ReadExactly(chunk.AsSpan(0,left));
            for(int j=0;j<left;j++)window[pos++&Mask]=chunk[j];
            return;
        }
        if(control<128)throw new InvalidDataException();
        left+=(control&31)<<16;
        end=Pair()+1;
        if(control>=192){
            int opt=Next();lc=opt%9;opt/=9;
            if(lc+opt%5>4||opt/5>4)throw new InvalidDataException();
            lpMask=(1<<(opt%5))-1;pbMask=(1<<(opt/5))-1;
        }
        if(control>=160){Array.Fill(probs,1024);state=d0=d1=d2=d3=0;}
        input.ReadExactly(packed.AsSpan(0,end));
        range=uint.MaxValue;code=0;at=5;
        for(int j=1;j<5;j++)code=code<<8|packed[j];
        Decode(left);
    }
    public void Fill(Span<byte> dest){
        while(!dest.IsEmpty){
            if(left==0)Block();
            int take=Math.Min(left,dest.Length);
            chunk.AsSpan(read,take).CopyTo(dest);
            read+=take;left-=take;dest=dest[take..];
        }
    }
    public void Finish(){if(left!=0||Next()!=0)throw new InvalidDataException("Niespójna długość danych.");}
}
