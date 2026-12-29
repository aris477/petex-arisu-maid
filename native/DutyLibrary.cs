using System;
using System.IO;
using System.Drawing;
using System.Collections.Generic;

sealed partial class Library {
    // Optional pack, independent of the base walk/idle/drag library.
    BinaryReader dutyFile;
    readonly Dictionary<int,Frame> duties=new Dictionary<int,Frame>();
    public Step[,] approach=new Step[2,209];
    public bool Ready{get{return dutyFile!=null;}}
    public const int AkimboKey=55000,AkimboLength=109;
    public const int SaluteKey=56000,SaluteLength=91;
    public const int ReplyKey=57000,ReplyLength=45;
    public const int LookKey=61000,LookLength=132;
    public static int LookStart(int view){return LookKey+view*LookLength;}
    public static int LookBase(int key){return key-(key-LookKey)%LookLength;}
    public const int DozeKey=63000,DozeLength=174;
    public static int DozeStart(int view){return DozeKey+view*DozeLength;}
    public static int DozeBase(int key){return key-(key-DozeKey)%DozeLength;}
    BinaryReader lookFile,dozeFile;
    public bool HasLook{get{return lookFile!=null;}}
    public bool HasDoze{get{return dozeFile!=null;}}
    // Match the mirrored right profile used immediately after a left jog.
    BinaryReader OpenViews(string path,int magic,int first,int length){
        var reader=OpenAction(path,magic,first,8*length);
        if(reader!=null)for(int i=0;i<length;i++)
            duties.Add(first+8*length+i,new Frame(duties[first+2*length+i]));
        return reader;
    }
    void CloseViews(ref BinaryReader reader,int first,int length){
        CloseAction(ref reader,first,9*length);
        for(int d=1;d<=8;d++)workBox.Remove(first+d*length);
    }
    public void DisableLook(){CloseViews(ref lookFile,LookKey,LookLength);}
    public void DisableDoze(){CloseViews(ref dozeFile,DozeKey,DozeLength);}
    public const int RestKey=58000,RestLength=187;
    BinaryReader akimboFile,saluteFile,replyFile,restFile;
    public bool HasRest{get{return restFile!=null;}}
    public bool HasReply{get{return replyFile!=null;}}
    public bool HasAkimbo{get{return Ready&&akimboFile!=null;}}
    public bool HasSalute{get{return saluteFile!=null;}}
    BinaryReader OpenAction(string path,int magic,int first,int length){
        BinaryReader reader=null;
        try {
            reader=new BinaryReader(File.OpenRead(path));
            if(reader.ReadInt32()!=magic||reader.ReadInt32()!=length)throw new InvalidDataException();
            var frames=new Frame[length];
            for(int j=0;j<length;j++){
                var f=frames[j]=new Frame(reader);
                if(!(f.x>-.81f&&f.y>-1.37f&&f.w>0&&f.h>0&&f.x+f.w<.81f&&f.y+f.h<.15f))
                    throw new InvalidDataException();
            }
            if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidDataException();
            for(int j=0;j<length;j++)duties.Add(first+j,frames[j]);
            return reader;
        }catch(IOException){}
         catch(InvalidDataException){}
         catch(UnauthorizedAccessException){}
        if(reader!=null)reader.Dispose();
        return null;
    }
    void CloseAction(ref BinaryReader reader,int first,int length){
        if(reader==null)return;
        reader.Dispose();reader=null;
        for(int i=0;i<length;i++)duties.Remove(first+i);
        workBox.Remove(first);
    }
    public void DisableAkimbo(){CloseAction(ref akimboFile,AkimboKey,AkimboLength);}
    public void DisableSalute(){CloseAction(ref saluteFile,SaluteKey,SaluteLength);}
    public void DisableReply(){CloseAction(ref replyFile,ReplyKey,ReplyLength);}
    public void DisableRest(){CloseAction(ref restFile,RestKey,RestLength);}
    public void DisableDuty(){
        DisableAkimbo();
        if(dutyFile!=null)dutyFile.Dispose();
        dutyFile=null;
        foreach(int key in new List<int>(duties.Keys))if(key<SaluteKey)duties.Remove(key);
    }
    public const int CleanKey=50000,DropKey=51000,CheerKey=52000;
    public const int CleanLength=102,DropLength=262,CheerLength=44;
    void OpenDuty(string name){
        try{
            dutyFile=new BinaryReader(File.OpenRead(name));
            if(dutyFile.ReadInt32()!=0x31305444||dutyFile.ReadInt32()!=442)
                throw new InvalidDataException();
            for(int i=0;i<442;i++){
                int k=dutyFile.ReadInt32();
                var f=new Frame(dutyFile);
                if(!(f.x>-.84f&&f.y>-1.4f&&f.w>0&&f.h>0&&f.x+f.w<.84f&&f.y+f.h<.18f)||duties.ContainsKey(k))
                    throw new InvalidDataException();
                duties.Add(k,f);
            }
            foreach(int start in new[]{CleanKey,DropKey,CheerKey}){
                int n=start==CleanKey?CleanLength:start==DropKey?DropLength:CheerLength;
                for(int j=0;j<n;j++)if(!duties.ContainsKey(start+j))throw new InvalidDataException();
            }
            for(int side=0;side<2;side++)for(int i=0;i<209;i++){
                Step s=new Step(dutyFile);
                if(!Has(s.key)||!(Math.Abs(s.x)<2&&Math.Abs(s.y)<.4))throw new InvalidDataException();
                approach[side,i]=s;
            }
            if(dutyFile.BaseStream.Position!=dutyFile.BaseStream.Length)throw new InvalidDataException();
        }catch(IOException){DisableDuty();}
         catch(InvalidDataException){DisableDuty();}
         catch(UnauthorizedAccessException){DisableDuty();}
    }
}
