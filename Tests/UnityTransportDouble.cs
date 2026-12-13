// Transport-only Unity replacement. It performs no I/O, JSON parsing or object fabrication.
using System;
using System.Collections.Generic;
namespace UnityEngine { public sealed class OfflineUnityMarker {} }
namespace UnityEngine.Networking {
 public sealed class UploadHandlerRaw { public readonly byte[] data; public UploadHandlerRaw(byte[] bytes) { data=bytes; } }
 public sealed class DownloadHandlerBuffer { public string text; }
 public sealed class UnityWebRequest : IDisposable {
  public static string ReplyBody; public static long ReplyStatus=200; public static bool NetworkFailure;
  public static UnityWebRequest Last; public static int Created;
  public readonly string url, method; public readonly Dictionary<string,string> Headers=new Dictionary<string,string>();
  public UploadHandlerRaw uploadHandler; public DownloadHandlerBuffer downloadHandler;
  public int timeout, redirectLimit; public bool Disposed; public long responseCode;
  public bool isNetworkError { get { return NetworkFailure; } }
  public bool isHttpError { get { return responseCode>=400; } }
  public UnityWebRequest(string address,string verb) { url=address; method=verb; Last=this; Created++; }
  public void SetRequestHeader(string name,string value) { Headers[name]=value; }
  public object SendWebRequest() { responseCode=ReplyStatus; downloadHandler.text=ReplyBody; return null; }
  public void Dispose() { Disposed=true; }
 }
}
