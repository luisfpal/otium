#pragma once
#include <stdint.h>

/// Answers from Python: a line of text for one job. Called on the job's own thread.
typedef void (*og_line)(int64_t job, const char *text);
/// Runs JavaScript and returns what it printed, in memory the caller frees. A text starting with "\x01" is an error.
typedef char *(*og_javascript)(const char *code);

/// Starts Python once. Returns NULL, or what went wrong, in memory the caller frees.
char *og_start(const char *home, const char *folder, og_line line, og_javascript javascript);
/// Calls engine.<function>(job, argument) and returns its text, in memory the caller frees. "\x01" starts an error.
char *og_call(const char *function, int64_t job, const char *argument);
