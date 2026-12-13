param()
$ErrorActionPreference='Stop'
$source=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'NewsReviewService.cs'))
$start=$source.IndexOf('        private static bool TryRoute(')
$end=$source.IndexOf('        private bool IsVerifiedPlayerArticle(', $start)
$methods=$source.Substring($start,$end-$start)
$test=@'
using System; using System.Text.RegularExpressions;
class Localization {
 public static string Loc(string key, object[] args) {
 switch(key) { case "SoftwareReviewHeader": return String.Format("Review of {0}", args); case "MultiplayerSoftwareReviewHeader": return String.Format("Review of {0} by {1}",args); case "PressBuildReviewHeader": return String.Format("Pre-release review of {0}",args); case "PressReleaseReviewHeader": return String.Format("{0} announces {1}",args); default: throw new Exception(); }
 }
 public static string[] LocAll(string key) { return new [] { "A look at {0}", "News about {0}", "{0} in development" }; }
}
class Utilities { public static string RobustStringFormat(string s,bool a,bool b,object[] values) { return String.Format(s,values); } }
class RoutingTest {
 enum ArticleKind { Release, MediaPreview, PressReaction, Development }
 class ArticleRoute { public ArticleKind Kind; public string Product; public string Company; }
__METHODS__
 static void Main() {
 int count=0;
 string product="测试 [OS] + 2.0";
 foreach(string template in Localization.LocAll("DevReviewHeader")) {
 ArticleRoute route; string title=String.Format(template,product);
 if(!TryRoute(title,out route) || route.Kind!=ArticleKind.Development || route.Product!=product || route.Company!=null) throw new Exception(title);
 Console.WriteLine("PASS Development: "+title); count++;
 }
 foreach(string title in new [] {"Review of "+product,"Pre-release review of "+product,"Player Co announces "+product}) {
 ArticleRoute route; if(!TryRoute(title,out route)||route.Kind==ArticleKind.Development||route.Product!=product) throw new Exception(title);
 Console.WriteLine("PASS legacy: "+title); count++;
 }
 foreach(string title in new [] {"Unrelated article", "", "News about ", "Review of "+product+" by Player Co"}) { ArticleRoute route; if(TryRoute(title,out route)) throw new Exception("Unexpected match "+title); count++; }
 Console.WriteLine("PASS total="+count+"; production TryRoute/TryMatchHeader extracted verbatim; real English UI.tyd title templates; formatter/localization shim, no game or network runtime.");
 }
}
'@
$test=$test.Replace('__METHODS__',$methods)
$cs=Join-Path $PSScriptRoot 'DevelopmentRoutingTests.generated.cs.txt'
[IO.File]::WriteAllText($cs,$test,[Text.Encoding]::UTF8)
$exe=Join-Path $PSScriptRoot 'DevelopmentRoutingTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 "/out:$exe" $cs
if($LASTEXITCODE -ne 0){throw 'Test compilation failed'}
& $exe
if($LASTEXITCODE -ne 0){throw 'Routing tests failed'}
