#!/bin/bash
# Tests the rules about exceptions to other rules: GR0031 and GR0034.
source "$(dirname "${BASH_SOURCE[0]}")/cases.sh"

# These only need the check that runs before the compiler.
CHECK="-t:GuardrailsCheck --no-restore"
P='namespace App; public static class Program { }'
hide() { printf '[System.Diagnostics.CodeAnalysis.SuppressMessage(%s)] ' "$1"; }

# Rules that are settled
CODE=$'#pragma warning disable CA1707 // Reason: testing.\n'"$P" case_ settled GR0031 "$LATEST" $SDK $CHECK
CODE=$'#pragma warning disable CA1000, CA1707 // Reason: testing.\n'"$P" case_ settled-second GR0031 "$LATEST" $SDK $CHECK
CODE=$'#pragma warning disable // Reason: testing.\n'"$P" case_ settled-all GR0031 "$LATEST" $SDK $CHECK
CODE=$'#pragma warning disable GR0012 // Reason: testing.\n'"$P" case_ settled-guardrails GR0031 "$LATEST" $SDK $CHECK
wait
CODE="${P/public/$(hide '"Naming", "CA1707:Names (all)", Justification = "Testing"') public}" case_ settled-attribute GR0031 "$LATEST" $SDK $CHECK
CODE="${P/public/$(hide '"Naming", checkId: "GR0013", Justification = "Testing"') public}" case_ settled-named GR0031 "$LATEST" $SDK $CHECK
CODE=$'#pragma warning disable CA2007 // Reason: testing.\n'"$P" case_ settled-more GR0031 "$LATEST<GuardrailsSettledRules>\$(GuardrailsSettledRules);CA2007</GuardrailsSettledRules>" $SDK $CHECK
CODE=$'#pragma warning disable CA1707\n'"$P" case_ settled-unexplained GR0011,GR0031 "$LATEST" $SDK $CHECK
wait
CODE=$'#pragma warning disable CA1000 // Reason: not CA1707 or GR0012.\n#pragma warning restore CA1707\n'"${P/public/$(hide '"Design", "CA1000", Justification = "CA1707 is on"') public}" case_ not-settled none "$LATEST" $SDK $CHECK
CODE=$'#pragma warning disable CA1707 // Reason: testing.\n'"$P" case_ no-settled-rule none "$LATEST<GuardrailsSuppress>GR0031</GuardrailsSuppress>" $SDK $CHECK
wait

[ ! -e "$WORK/failed" ]
