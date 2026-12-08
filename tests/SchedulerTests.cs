using System;
using SmartMouseTiler;
class SchedulerTests {
 static int p,f;static void C(string n,bool b){Console.WriteLine((b?"ok ":"FAIL ")+n);if(b)p++;else f++;}
 static int Main(){var q=new SyncScheduler(5000);q.Completed(100);C("TC-29 idle heartbeat due only at interval",!q.IsDue(5099)&&q.IsDue(5100));q.Request(200,75);C("TC-29 event advances heartbeat",!q.IsDue(274)&&q.IsDue(275));q.Completed(275);C("TC-29 event resets insurance heartbeat",!q.IsDue(5100)&&q.IsDue(5275));q.Request(300,75);q.Request(340,75);C("TC-29 events debounce",!q.IsDue(400)&&q.IsDue(415));Console.WriteLine("PASS="+p+" FAIL="+f);return f==0?0:1;}
}
