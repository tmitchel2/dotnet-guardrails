# Turning a correction into a rule

If you correct the same mistake twice, in a review or in a conversation with an agent, stop it from being made again. Text in `AGENTS.md` can be missed, and a comment on a pull request only helps once.

A coding agent usually copies the nearest code, edits the file that is open, and takes the shortest way that compiles. Make that way the right one.

## Use the first of these that works

1. **Change the code so that the mistake cannot be made.** Remove the parameter that is passed wrongly, make the type unable to hold the wrong value, or give the work to one class. This is the strongest, and nothing has to check it.
2. **Use a rule that exists.** Set a compiler, Microsoft or Roslynator rule to `warning` in `.editorconfig`, and add it to `GuardrailsSettledRules` if no file should be an exception ([GR0031](GR0031.md)).
3. **Ban the API**, and say what to use instead ([GR0029](GR0029.md)). If it takes judgement to use well, allow it only in the code that wraps it.
4. **Leave out the reference** that makes it possible ([GR0033](GR0033.md)).
5. **Write a rule**, here if every repository should have it. The message says how to fix the cause.
6. **Write it down**, in `AGENTS.md`, only if it takes judgement.

## Then clean up

1. Turn the rule on first, so that no new cases are added.
2. Fix the old cases, because the next change will copy them.
3. Delete the text that the rule replaces.

These ideas are from talks by Lauren Tan about Dune, the framework of Grok Bot: [a workshop](https://www.youtube.com/watch?v=Cmoh-yR-usA) and [All Code Is Slop (Except Mine)](https://ai.engineer/talks/O_zcc6Xl12g-all-code-is-slop-except-mine).
