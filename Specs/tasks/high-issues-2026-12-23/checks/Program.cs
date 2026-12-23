using System;
using System.Collections.Generic;

// Each check returns null when it passes, otherwise the reason it failed.
var checks = new List<(string Name, Func<string> Run)>();
checks.AddRange(RoundAndScoringChecks.All());
checks.AddRange(RecoveryChecks.All());

var failures = 0;
foreach (var check in checks)
{
    string failure;
    try { failure = check.Run(); }
    catch (Exception exception) { failure = exception.ToString(); }
    if (failure == null) Console.WriteLine("PASS " + check.Name);
    else { failures++; Console.WriteLine("FAIL " + check.Name + ": " + failure); }
}
Console.WriteLine($"{checks.Count - failures}/{checks.Count} checks passed");
return failures == 0 ? 0 : 1;
