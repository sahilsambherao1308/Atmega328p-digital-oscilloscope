/*
 * Module: buffer.h
 * Target: ATmega328P
 *
 * Description:
 * ADC sample buffer interface.
 */

#ifndef BUFFER_H
#define BUFFER_H

#include <stdint.h>


/*
 * Reset the sample buffer.
 *
 * Sets the sample count to zero.
 */
void sample_buffer_reset(void);


/*
 * Store one ADC sample.
 *
 * Returns:
 * 1 = Sample stored successfully.
 * 0 = Buffer is full.
 */
uint8_t sample_buffer_store(uint16_t sample);


/*
 * Get the number of stored samples.
 */
uint16_t sample_buffer_count(void);


/*
 * Check whether the sample buffer is full.
 *
 * Returns:
 * 1 = Full.
 * 0 = Not full.
 */
uint8_t sample_buffer_is_full(void);


/*
 * Read a sample from the buffer.
 *
 * index = Sample position.
 * sample = Pointer where the reading is stored.
 *
 * Returns:
 * 1 = Reading retrieved successfully.
 * 0 = Invalid index or pointer.
 */
uint8_t sample_buffer_read(
    uint16_t index,
    uint16_t *sample
);


#endif