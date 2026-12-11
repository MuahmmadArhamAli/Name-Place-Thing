using NamePlaceThing.Answers;
var count = 0;
void Check(bool ok, string name) { count++; if (!ok) throw new Exception(name); }
Check(AnswerParser.TryParse("  apple Pie  \n\nAPPLE Pie\nApple  Pie\r\n", "A", out var parsed, out _), "parse");
Check(parsed.SequenceEqual(new[] { "apple Pie", "Apple  Pie" }), "trim case dedupe internal spaces");
Check(!AnswerParser.TryParse("Apple\nBanana", "A", out _, out var error) && error.Contains("2"), "wrong letter line");
Check(!AnswerParser.TryParse(new string('A',257), "A", out _, out _), "line bound");
var server = new AnswerSystem(1, "A", new[] { "name" });
DraftChunk Chunk(long v, string text, bool final = true, int offset = 0) => new() { Round=1, CategoryId="name", Version=v, Text=text, Final=final, Offset=offset };
Check(!server.Receive("stable", Chunk(1,"Apple"), false,0).Committed, "eligibility");
Check(server.Receive("stable", Chunk(1,"Apple"),true,1).Committed,"accept");
Check(server.Receive("stable", Chunk(1,"Apple"),true,2).Error!=null,"stale version");
Check(server.Receive("stable", Chunk(2,"Banana"),true,3).Error!=null,"reject whole category");
var bad = Chunk(3,"Apple"); bad.CategoryId="fake";
Check(server.Receive("stable",bad,true,4).Error!=null,"category");
bad=Chunk(3,"Apple");bad.Round=2;
Check(server.Receive("stable",bad,true,5).Error!=null,"round");
Check(server.Receive("stable",Chunk(3,new string('A',2049)),true,6).Error!=null,"chunk byte bound");
Check(server.Receive("stable",Chunk(3,"A",false),true,7).NextOffset==1,"staging");
Check(server.Receive("stable",Chunk(3,"pple",true,2),true,8).Error!=null,"chunk order");
Check(server.Receive("stable",Chunk(3,"pple",true,1),true,9).Committed,"chunk commit");
var many=string.Join("\n",Enumerable.Range(0,10000).Select(x=>"Answer "+x));
var offset=0; var now=10.0;
while(offset<many.Length) { var slice=AnswerParser.Slice(many,offset); var ack=server.Receive("stable",Chunk(4,slice,offset+slice.Length==many.Length,offset),true,now); Check(ack.Error==null,"unlimited chunks");offset+=slice.Length;now+=.12; }
server.Lock();
Check(server.Receive("stable",Chunk(5,"Altered"),true,now+1).Error!=null,"lock");
var retained=server.CopyLockedAnswers();Check(retained["stable"]["name"].Length==10000,"retains unlimited under stable identity");
retained["stable"]["name"][0]="Mutated";Check(server.CopyLockedAnswers()["stable"]["name"][0]!="Mutated","copy isolation");
var rate=new AnswerSystem(1,"A",new[]{"name"});
for(var i=1;i<=10;i++) Check(rate.Receive("id",Chunk(i,"Apple"),true,0).Committed,"rate allowed");
Check(rate.Receive("id",Chunk(11,"Apple"),true,0).Error!=null,"rate rejected");
var handler=new Handler();var local=new DraftSystem(handler);handler.System=local;
local.Configure(1,"A",new[]{"name"},true,false);local.Edit("name","Apple",0);local.RequestDone();local.Tick(.01);
Check(handler.Sent.Count==1&&!handler.Done,"Done waits for acknowledgement");
local.Edit("name","Apricot",.02);local.Acknowledge(new(){Round=1,CategoryId="name",Version=1,Committed=true});
Check(local.Present()[0].Status!="Saved","stale acknowledgement not saved");local.Tick(.5);
local.Acknowledge(new(){Round=1,CategoryId="name",Version=2,Committed=true});local.Tick(.7);Check(handler.Done,"Done after latest acknowledgement");
handler.Done=false;local.Edit("name","Avocado",1);local.Tick(2);local.Configure(1,"A",new[]{"name"},false,true);local.Acknowledge(new(){Round=1,CategoryId="name",Version=3,Committed=true});
Check(local.Present()[0].Status.Contains("Unsaved"),"locked acknowledgement stays unsaved");
var serializedHandler=new Handler();var serializedLocal=new DraftSystem(serializedHandler);
serializedLocal.Configure(1,"A",new[]{"name"},true,false);serializedLocal.Edit("name","Apple",0);serializedLocal.RequestDone();serializedLocal.Tick(.01);
Check(serializedHandler.Sent.Count==1&&!serializedHandler.Done,"empty-error success waits for acknowledgement");
serializedLocal.Acknowledge(new(){Round=1,CategoryId="name",Version=1,Committed=true,Error=string.Empty});
Check(serializedLocal.Present()[0].Status=="Saved","JsonUtility empty-error success is saved");
serializedLocal.Tick(.2);Check(serializedHandler.Done,"Done flush completes after empty-error acknowledgement");
serializedHandler.Done=false;serializedLocal.Edit("name","Apricot",1);serializedLocal.RequestDone();serializedLocal.Tick(1.01);
serializedLocal.Acknowledge(new(){Round=1,CategoryId="name",Version=2,Error="Save rejected"});serializedLocal.Tick(1.2);
Check(serializedLocal.Present()[0].Status=="Save rejected"&&!serializedHandler.Done,"nonempty rejection remains visible and cancels Done");
Console.WriteLine($"Passed {count} assertions.");
class Handler : IAnswersHandler
{
 public DraftSystem System;public List<DraftChunk> Sent=new();public bool Done;
 public void SendDraftChunk(DraftChunk chunk)=>Sent.Add(chunk);
 public void SendAcknowledgedDone()=>Done=true;
 public void OnDraftsChanged(){}
}
