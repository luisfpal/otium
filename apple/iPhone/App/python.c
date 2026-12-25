#include "python.h"
#include <Python/Python.h>
#include <stdlib.h>
#include <string.h>

static og_line send_line;
static og_javascript run_javascript;
static PyObject *engine;

static PyObject *otium_line(PyObject *self, PyObject *args) {
    long long job;
    const char *text;
    if (!PyArg_ParseTuple(args, "Ls", &job, &text)) return NULL;
    Py_BEGIN_ALLOW_THREADS
    send_line(job, text);
    Py_END_ALLOW_THREADS
    Py_RETURN_NONE;
}

static PyObject *otium_javascript(PyObject *self, PyObject *args) {
    const char *code;
    char *printed;
    if (!PyArg_ParseTuple(args, "s", &code)) return NULL;
    Py_BEGIN_ALLOW_THREADS
    printed = run_javascript(code);
    Py_END_ALLOW_THREADS
    PyObject *result;
    if (printed[0] == '\x01') {
        PyErr_SetString(PyExc_RuntimeError, printed + 1);
        result = NULL;
    } else {
        result = PyUnicode_FromString(printed);
    }
    free(printed);
    return result;
}

static PyMethodDef methods[] = {
    {"line", otium_line, METH_VARARGS, NULL},
    {"javascript", otium_javascript, METH_VARARGS, NULL},
    {NULL, NULL, 0, NULL},
};
static struct PyModuleDef module = {PyModuleDef_HEAD_INIT, "otium", NULL, -1, methods, NULL, NULL, NULL, NULL};
static PyMODINIT_FUNC make_module(void) { return PyModule_Create(&module); }

static char *current_error(void) {
    PyObject *error = PyErr_GetRaisedException();
    PyObject *text = error ? PyObject_Str(error) : NULL;
    const char *utf8 = text ? PyUnicode_AsUTF8(text) : NULL;
    if (!utf8) utf8 = "Python failed without a message";
    char *out = malloc(strlen(utf8) + 2);
    out[0] = '\x01';
    strcpy(out + 1, utf8);
    Py_XDECREF(text);
    Py_XDECREF(error);
    PyErr_Clear();
    return out;
}

char *og_start(const char *home, const char *folder, og_line line, og_javascript javascript) {
    send_line = line;
    run_javascript = javascript;
    PyImport_AppendInittab("otium", make_module);

    PyPreConfig before;
    PyPreConfig_InitIsolatedConfig(&before);
    before.utf8_mode = 1;
    PyStatus status = Py_PreInitialize(&before);
    if (PyStatus_Exception(status)) return strdup(status.err_msg);

    PyConfig config;
    PyConfig_InitIsolatedConfig(&config);
    config.write_bytecode = 0;
    config.install_signal_handlers = 0;
    PyConfig_SetBytesString(&config, &config.home, home);
    status = Py_InitializeFromConfig(&config);
    PyConfig_Clear(&config);
    if (PyStatus_Exception(status)) return strdup(status.err_msg);

    char *failure = NULL;
    PyObject *path = PySys_GetObject("path"), *entry = PyUnicode_FromString(folder);
    PyList_Insert(path, 0, entry);
    Py_DECREF(entry);
    engine = PyImport_ImportModule("engine");
    if (!engine) failure = current_error();
    PyEval_SaveThread();
    return failure;
}

char *og_call(const char *function, int64_t job, const char *argument) {
    PyGILState_STATE state = PyGILState_Ensure();
    PyObject *answer = PyObject_CallMethod(engine, function, "Ls", (long long)job, argument);
    const char *utf8 = answer ? PyUnicode_AsUTF8(answer) : NULL;
    char *out = utf8 ? strdup(utf8) : current_error();
    Py_XDECREF(answer);
    PyGILState_Release(state);
    return out;
}
