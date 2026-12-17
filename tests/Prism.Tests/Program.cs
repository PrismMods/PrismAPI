using Prism;

int failed = 0;
void Check(string name, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}"); if(!ok) failed++; }

// Renames: forwards and backwards.
string[] v1 = { "scrMarginTracker", "scrController", "scrConductor", "scrFloor" };
string[] v2 = { "scrTrackerMargin", "scrController", "scrConductor", "scrFloor" };
Check("word swap new name", NameMatch.Best(v2, "scrMarginTracker") == "scrTrackerMargin");
Check("word swap old name", NameMatch.Best(v1, "scrTrackerMargin") == "scrMarginTracker");
Check("plural rename", NameMatch.Best(new[] { "AddHits", "Hide", "Hit" }, "AddHit") == "AddHits");
Check("case change", NameMatch.Best(new[] { "percentxacc" }, "percentXAcc") == "percentxacc");
Check("no false match", NameMatch.Best(new[] { "Hide", "Hint" }, "Hit") == null);
Check("ambiguous -> null", NameMatch.Best(new[] { "AddHitA", "AddHitB" }, "AddHit") == null);
Check("word key", NameMatch.WordKey("scrMarginTracker") == "margin|scr|tracker");
Check("word key acronym", NameMatch.WordKey("percentXAcc") == "acc|percent|x");

// Judgements: every game naming maps to a stable value.
Check("XPerfect", Pure.Judge("XPerfect") == Judgement.Perfect);
Check("old Perfect", Pure.Judge("Perfect") == Judgement.Perfect);
Check("FailMiss", Pure.Judge("FailMiss") == Judgement.Miss);
Check("TooLate", Pure.Judge("TooLate") == Judgement.TooLate);
Check("unknown", Pure.Judge("SomethingNew") == Judgement.Unknown);

// Versions for auto-update.
Check("1.2.10 > 1.2.9", Pure.CompareVersions("1.2.10", "1.2.9") > 0);
Check("v-prefix equal", Pure.CompareVersions("v1.0.0", "1.0") == 0);
Check("release > beta", Pure.CompareVersions("1.0.0", "1.0.0-beta2") > 0);
Check("older", Pure.CompareVersions("0.9", "1.0.0") < 0);

Console.WriteLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
return failed;
