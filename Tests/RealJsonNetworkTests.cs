using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using AIReviewMod.Network;
using UnityEngine.Networking;
class RealJsonNetworkTests {
 static int checks, failures;
 static readonly JavaScriptSerializer Independent = new JavaScriptSerializer { MaxJsonLength=32*1024*1024 };
 const string DummyCredential="offline-fixture-not-a-real-key";
 static string Fixtures;
 static void Assert(bool value,string name) { checks++; Console.WriteLine((value?"PASS ":"FAIL ")+name); if(!value) failures++; }
 static AiClientSettings Settings() { return new AiClientSettings { Url="https://api.deepseek.invalid/v1", ApiKey=DummyCredential, Model="deepseek-chat", TimeoutSeconds=17 }; }
 static string Fixture(string name) { return File.ReadAllText(Path.Combine(Fixtures,name),Encoding.UTF8); }
 static void Drain(IEnumerator e) { try { while(e.MoveNext()) {} } finally { (e as IDisposable).Dispose(); } }
 static AiCallResult Chat(string body,long status,AiChatMessage[] messages) {
  UnityWebRequest.ReplyBody=body; UnityWebRequest.ReplyStatus=status; AiCallResult result=null; int calls=0;
  Drain(new AiHttpClient().Chat(Settings(),messages,r=>{result=r;calls++;}));
  Assert(calls==1 && UnityWebRequest.Last.Disposed,"chat callback once / request disposed status="+status); return result;
 }
 static AiModelListResult Models(string body,long status) {
  UnityWebRequest.ReplyBody=body; UnityWebRequest.ReplyStatus=status; AiModelListResult result=null; int calls=0;
  Drain(new AiHttpClient().ListModels(Settings(),r=>{result=r;calls++;}));
  Assert(calls==1 && UnityWebRequest.Last.Disposed,"models callback once / disposed status="+status); return result;
 }
 static void Reject(string text) { bool threw=false; try { AiJsonCodec.Decode(text); } catch(FormatException) { threw=true; } Assert(threw,"strict JSON reject "+Independent.Serialize(text)); }
 static int Main(string[] args) {
  Fixtures=args[0]; Console.WriteLine("Production codec + transport-only Unity doubles; independent parser: System.Web.Extensions JavaScriptSerializer");
  var messages=new[]{new AiChatMessage("system","评测\n只输出\t文本"),new AiChatMessage("user","quote=\" slash=\\ control=\u0000\b\f\r emoji=\ud83d\ude80 中文 </script>"),new AiChatMessage("assistant","")};
  var chat=Chat(Fixture("deepseek-chat.json"),200,messages);
  Assert(chat.Success && chat.Content=="你好，世界！\nOK 🚀" && chat.HttpStatus==200,"DeepSeek chat success shape with usage, finish_reason, escaped Unicode");
  var request=UnityWebRequest.Last; string wire=Encoding.UTF8.GetString(request.uploadHandler.data);
  File.WriteAllText(Path.Combine(Fixtures,"../Artifacts/captured-request.json"),wire,new UTF8Encoding(false));
  var independent=(Dictionary<string,object>)Independent.DeserializeObject(wire);
  var parsed=(Dictionary<string,object>)AiJsonCodec.Decode(wire);
  Assert((string)independent["model"]=="deepseek-chat" && (bool)independent["stream"]==false && independent.Count==3,"independent parser validates complete real outbound JSON field types");
  var actual=(object[])independent["messages"]; var own=(List<object>)parsed["messages"];
  Assert(actual.Length==messages.Length && own.Count==messages.Length,"request roundtrip preserves message count");
  for(int i=0;i<messages.Length;i++) { var m=(Dictionary<string,object>)actual[i]; var n=(Dictionary<string,object>)own[i]; Assert((string)m["role"]==messages[i].Role && (string)m["content"]==messages[i].Content && (string)n["content"]==messages[i].Content,"independent + production roundtrip role/content #"+i); }
  Assert(request.method=="POST" && request.url=="https://api.deepseek.invalid/v1/chat/completions" && request.Headers["Content-Type"]=="application/json" && request.Headers["Authorization"]=="Bearer "+DummyCredential && request.redirectLimit==0 && request.timeout==17,"POST endpoint/content-type/auth/timeout/redirect policy captured without network");
  var models=Models(Fixture("deepseek-models.json"),200);
  Assert(models.Success && String.Join(",",models.Models)=="deepseek-chat,deepseek-reasoner","DeepSeek list object/data/id shape parsed from literal JSON");
  Assert(UnityWebRequest.Last.method=="GET" && UnityWebRequest.Last.url=="https://api.deepseek.invalid/v1/models" && UnityWebRequest.Last.uploadHandler==null,"model GET endpoint has no body");
  var reasoner=Chat(Fixture("deepseek-reasoner.json"),200,messages);
  Assert(reasoner.Success && reasoner.Content=="最终答案" && !reasoner.Content.Contains("内部"),"reasoning_content ignored, final message.content retained");
  foreach(string invalid in new[]{"", "{", "{\"data\":[]", "{\"data\":[],}", "{\"data\":[],\"data\":[]}", "{\"x\":01}", "{\"x\":NaN}", "[true,]", "{} trailing", "\"bad\ntext\"", "\"\\uD800\""}) Reject(invalid);
  foreach(string b in new[]{"<html>gateway</html>","{\"data\":["}) Assert(Models(b,200).ErrorCode=="json_parse_error","models malformed JSON distinguished");
  Assert(Models("{\"object\":\"list\"}",200).ErrorCode=="missing_data","models missing data distinguished");
  Assert(Models("{\"data\":null}",200).ErrorCode=="invalid_response","models wrong data type distinguished");
  Assert(Models("{\"data\":[]}",200).Success,"empty data is valid model list");
  Assert(Chat("{}",200,messages).ErrorCode=="missing_choices","chat missing choices distinguished");
  Assert(Chat("{\"choices\":[{\"message\":{\"content\":null}}]}",200,messages).ErrorCode=="invalid_response","chat null content is not success");
  Assert(Chat("{\"choices\":[",200,messages).ErrorCode=="json_parse_error","chat malformed JSON distinguished");
  var filtered=Models("{\"data\":[{\"id\":\"z\"},{\"id\":\"a\"},{\"id\":\"z\"},{\"id\":\"bad name\"},{\"id\":\""+DummyCredential+"\"}]}",200);
  Assert(filtered.Success && String.Join(",",filtered.Models)=="a,z","real JSON model IDs filtered/sorted/deduplicated");
  foreach(var category in new[]{new[]{"deepseek-422.json","请求校验"},new[]{"error-model.json","完整 ID"},new[]{"error-messages.json","消息结构"},new[]{"error-parameter.json","请求参数"}}) {
   var result=Chat(Fixture(category[0]),422,messages);
   Assert(!result.Success && result.ErrorCode=="http_error" && result.HttpStatus==422 && result.ErrorMessage.StartsWith("HTTP 422") && result.ErrorMessage.Contains(category[1]) && !result.ErrorMessage.Contains(DummyCredential),"422 fixture classification and no credential reflection: "+category[0]);
  }
  var unknown=Chat("{\"error\":{\"message\":\""+DummyCredential+"\"}}",422,messages);
  Assert(unknown.ErrorMessage.Contains("可能") && !unknown.ErrorMessage.Contains(DummyCredential),"422 unknown reason remains uncertain and safe");
  var large=new StringBuilder("{\"data\":["); for(int i=0;i<5000;i++){if(i!=0)large.Append(',');large.Append("{\"id\":\"provider/model-").Append(i).Append("\"}");} large.Append("]}");
  Assert(Models(large.ToString(),200).Models.Length==5000,"real JSON 5000-entry model list accepted");
  var tooMany=new StringBuilder("{\"data\":[");for(int i=0;i<100001;i++){if(i!=0)tooMany.Append(',');tooMany.Append("null");}tooMany.Append("]}");
  Assert(Models(tooMany.ToString(),200).ErrorCode=="response_limit","real JSON 100001-entry model limit classified");
  Assert(Models(new string(' ',16*1024*1024+1),200).ErrorCode=="response_limit","actual >16Mi response distinguished");
  UnityWebRequest.NetworkFailure=true; Assert(Chat("",0,messages).ErrorCode=="transport_error","transport error separate from HTTP422"); UnityWebRequest.NetworkFailure=false;
  Console.WriteLine("RESULT checks="+checks+" failures="+failures); return failures==0?0:1;
 }
}
