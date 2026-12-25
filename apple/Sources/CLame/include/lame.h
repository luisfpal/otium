// The few functions of LAME the app calls. The code itself is inside VLC's engine.
#pragma once
typedef struct lame_global_struct *lame_t;
lame_t lame_init(void);
int lame_set_in_samplerate(lame_t, int);
int lame_set_num_channels(lame_t, int);
int lame_set_VBR(lame_t, int);
int lame_set_VBR_quality(lame_t, float);
int lame_set_quality(lame_t, int);
int lame_set_bWriteVbrTag(lame_t, int);
int lame_init_params(lame_t);
int lame_encode_buffer_ieee_float(lame_t, const float *left, const float *right, int samples, unsigned char *out, int size);
int lame_encode_flush(lame_t, unsigned char *out, int size);
unsigned long lame_get_lametag_frame(lame_t, unsigned char *out, unsigned long size);
int lame_close(lame_t);
