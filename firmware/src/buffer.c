/*
 * Module: buffer.c
 * Target: ATmega328P
 *
 * Description:
 * Stores and retrieves ADC samples.
 */

#include <stdint.h>

#include <util/atomic.h>

#include "project_config.h"
#include "buffer.h"


// ============================================
// SAMPLE BUFFER STORAGE
// ============================================

/*
 * ADC sample array.
 *
 * volatile:
 * This array is written by the ADC interrupt
 * and read by the main program.
 *
 * uint16_t:
 * Each sample occupies 2 bytes.
 */
static volatile uint16_t adc_sample_buffer[ADC_BUFFER_SIZE];


/*
 * Number of valid samples currently stored.
 *
 * uint16_t is required because the buffer
 * can contain 500 samples.
 *
 * A uint8_t cannot represent 500.
 */
static volatile uint16_t stored_sample_count = 0;


// ============================================
// BUFFER RESET
// ============================================

void sample_buffer_reset(void)
{
    /*
     * This operation may be called while interrupts
     * are enabled.
     *
     * ATOMIC_BLOCK temporarily disables interrupts
     * and restores the previous interrupt state.
     */
    ATOMIC_BLOCK(ATOMIC_RESTORESTATE)
    {
        stored_sample_count = 0;
    }
}


// ============================================
// STORE ADC SAMPLE
// ============================================

uint8_t sample_buffer_store(uint16_t sample)
{
    /*
     * Check whether the buffer has reached capacity.
     */
    if (stored_sample_count >= ADC_BUFFER_SIZE)
    {
        return 0;
    }

    /*
     * Store the ADC reading at the current position.
     */
    adc_sample_buffer[stored_sample_count] = sample;

    /*
     * Increase the number of valid samples.
     */
    stored_sample_count++;

    return 1;
}


// ============================================
// GET SAMPLE COUNT
// ============================================

uint16_t sample_buffer_count(void)
{
    uint16_t count;

    /*
     * On an 8-bit AVR, a 16-bit read requires
     * more than one instruction.
     *
     * Prevent an interrupt from modifying the
     * value halfway through this read.
     */
    ATOMIC_BLOCK(ATOMIC_RESTORESTATE)
    {
        count = stored_sample_count;
    }

    return count;
}


// ============================================
// CHECK BUFFER STATUS
// ============================================

uint8_t sample_buffer_is_full(void)
{
    return (sample_buffer_count() >= ADC_BUFFER_SIZE);
}


// ============================================
// READ ADC SAMPLE
// ============================================

uint8_t sample_buffer_read(
    uint16_t index,
    uint16_t *sample)
{
    uint8_t valid = 0;

    /*
     * Validate destination pointer.
     */
    if (sample == 0)
    {
        return 0;
    }

    /*
     * Perform an atomic read.
     *
     * This also ensures that the sample is valid
     * according to the current stored count.
     */
    ATOMIC_BLOCK(ATOMIC_RESTORESTATE)
    {
        if (index < stored_sample_count)
        {
            *sample = adc_sample_buffer[index];

            valid = 1;
        }
    }

    return valid;
}