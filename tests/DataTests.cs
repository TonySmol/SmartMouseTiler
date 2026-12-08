using System;
using SmartMouseTiler;
class DataTests {
 static int pass,fail;static void C(string n,bool b){Console.WriteLine((b?"ok ":"FAIL ")+n);if(b)pass++;else fail++;}
 static int Main(){var s=Settings.Parse("\uFEFFexclude_process=one.exe;two.exe\nexclude_class=Foo;Bar\ngaps=3\nhotkey_cycle=nonsense\n");C("TC-22 semicolon preserves all exclusion tokens",s.ExcludeProcess=="one.exe;two.exe"&&s.ExcludeClass=="Foo;Bar");C("TC-22 odd gap rejected",s.Gaps==6);C("TC-23 invalid hotkey falls back to Ctrl+Alt default (alpha4: Ctrl+Alt+C)",s.HotkeyCycle=="Ctrl+Alt+C");uint mods,key;C("TC-23 F12 modifiers",HotkeyParser.TryParse("Ctrl+Shift+Alt+F12",out mods,out key)&&mods==7&&key==123);C("TC-23 Unicode is not a virtual key",!HotkeyParser.TryParse("Win+Ж",out mods,out key));C("TC-24 malformed session keys rejected",SessionStore.Parse("v1|oops=0x1234|bad=42|xxx=M|xxxx=0,0,400,300").Count==0);Console.WriteLine("PASS="+pass+" FAIL="+fail);return fail==0?0:1;}
}
