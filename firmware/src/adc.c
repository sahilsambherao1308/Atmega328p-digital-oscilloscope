/*
 * Module: adc.c
 * Target: ATmega328P
 * 
 * Description:
 * ADC driver using:
 * - Hardware auto-triggering
 * - Timer1 Compare Match B
 * - ADC conversion-complete interrupt
 * - Sample buffer storage
 */

#include <avr/io.h>
#include <avr/interrupt.h>
#include <stdint.h>

#include <util/atomic.h>

#include "project_config.h"
#include "adc.h"
#include "buffer.h"


// ============================================
// ADC INTERNAL STATE
// ============================================

/*
 * Target number of samples for this acquisition.
 *
 * Written by the main program before Timer1 starts.
 */
static volatile uint16_t adc_target_samples = 0;


/*
 * Number of samples successfully acquired.
 *
 * Incremented by the ADC interrupt.
 */
static volatile uint16_t adc_captured_samples = 0;


/*
 * Indicates whether an acquisition is active.
 */
static volatile uint8_t adc_active = 0;


/*
 * Indicates whether the requested sample count
 * has been collected.
 */
static volatile uint8_t adc_complete_flag = 0;


// ============================================
// ADC CONFIGURATION
// ============================================

void adc_init(void)
{
    /*
     * Select AVCC as reference voltage.
     *
     * REFS1:0 = 01
     *
     * Select ADC0.
     *
     * MUX3:0 = 0000
     *
     * Right-adjust the conversion result.
     *
     * ADLAR = 0
     */
    ADMUX = (1 << REFS0);


    /*
     * Select Timer1 Compare Match B as
     * ADC auto-trigger source.
     *
     * ADTS2:0 = 101
     */
    ADCSRB = (1 << ADTS2) | (1 << ADTS0);


    /*
     * Disable the digital input buffer on ADC0.
     */
    DIDR0 |= (1 << ADC0D);


    /*
     * Configure ADC:
     *
     * ADEN  = 1: Enable ADC.
     * ADPS2 = 1
     * ADPS1 = 1
     * ADPS0 = 1
     *
     * Prescaler = 128.
     *
     * ADC clock = 16 MHz / 128
     *            = 125 kHz.
     *
     * Auto-trigger and ADC interrupt are
     * deliberately disabled during warm-up.
     */
    ADCSRA = (1 << ADEN)  |
             (1 << ADPS2) |
             (1 << ADPS1) |
             (1 << ADPS0);


    /*
     * Perform one dummy conversion.
     *
     * The first conversion after ADC enable
     * requires approximately 25 ADC clock cycles.
     *
     * We discard this result so that the actual
     * acquisition begins with normal conversions.
     */
    ADCSRA |= (1 << ADSC);


    /*
     * Wait for the first conversion to complete.
     *
     * This polling operation happens only once
     * during initialization, not during acquisition.
     */
    while (ADCSRA & (1 << ADSC))
    {
    }


    /*
     * Read the dummy result.
     *
     * ADCL must be read before ADCH.
     */
    volatile uint8_t dummy_low = ADCL;
    volatile uint8_t dummy_high = ADCH;

    (void)dummy_low;
    (void)dummy_high;


    /*
     * Clear any pending ADC conversion flag.
     *
     * ADIF is a write-one-to-clear flag.
     *
     * Enable ADC conversion-complete interrupt.
     *
     * ADATE remains zero until a capture is armed.
     */
    ADCSRA = (1 << ADEN)  |
             (1 << ADIE)  |
             (1 << ADIF)  |
             (1 << ADPS2) |
             (1 << ADPS1) |
             (1 << ADPS0);


    /*
     * Clear any stale Timer1 Compare-B flag.
     *
     * Timer1 will be configured separately.
     */
    TIFR1 = (1 << OCF1B);
}


// ============================================
// START ADC ACQUISITION
// ============================================

uint8_t adc_start_capture(uint16_t sample_count)
{
    /*
     * Validate requested sample count.
     */
    if (sample_count == 0 ||
        sample_count > ADC_BUFFER_SIZE)
    {
        return 0;
    }

    /*
     * Reject a new capture if another capture
     * is currently active or conversion is in progress.
     */
    if (adc_active || (ADCSRA & (1 << ADSC)))
    {
        return 0;
    }

    /*
     * The caller must ensure Timer1 is stopped.
     *
     * Reset the sample buffer.
     */
    sample_buffer_reset();


    // ========================================
    // STEP 1: PREPARE ADC AUTO-TRIGGER MODE
    // ========================================

    /*
     * Disable ADC completion interrupt during
     * the priming conversion.
     *
     * ADATE is enabled.
     * ADSC starts one software-initiated conversion.
     *
     * ADIF = 1 clears any previous completion flag.
     */
    ADCSRA = (1 << ADEN)  |
             (1 << ADATE) |
             (1 << ADSC)  |
             (1 << ADIF)  |
             (1 << ADPS2) |
             (1 << ADPS1) |
             (1 << ADPS0);


    // ========================================
    // STEP 2: WAIT FOR PRIMING CONVERSION
    // ========================================

    /*
     * This is a one-time startup wait.
     *
     * Timer1 is stopped, so no periodic trigger
     * can arrive during this operation.
     */
    while (ADCSRA & (1 << ADSC))
    {
    }


    /*
     * Read and discard the priming result.
     *
     * ADCL must be read before ADCH.
     */
    uint8_t dummy_low = ADCL;
    uint8_t dummy_high = ADCH;

    (void)dummy_low;
    (void)dummy_high;


    // ========================================
    // STEP 3: CLEAR PENDING HARDWARE FLAGS
    // ========================================

    /*
     * Clear ADC conversion-complete flag.
     */
    ADCSRA = (1 << ADEN)  |
             (1 << ADATE) |
             (1 << ADIF)  |
             (1 << ADPS2) |
             (1 << ADPS1) |
             (1 << ADPS0);

    /*
     * Clear any old Timer1 Compare-B event.
     */
    TIFR1 = (1 << OCF1B);


    // ========================================
    // STEP 4: PREPARE ACQUISITION STATE
    // ========================================

    ATOMIC_BLOCK(ATOMIC_RESTORESTATE)
    {
        adc_target_samples = sample_count;

        adc_captured_samples = 0;

        adc_complete_flag = 0;

        adc_active = 1;

        /*
         * Enable ADC completion interrupt.
         *
         * ADATE remains enabled.
         * ADC is now ready for Timer1 triggers.
         */
        ADCSRA = (1 << ADEN)  |
                 (1 << ADATE) |
                 (1 << ADIE)  |
                 (1 << ADIF)  |
                 (1 << ADPS2) |
                 (1 << ADPS1) |
                 (1 << ADPS0);
    }

    /*
     * ADC is armed.
     * Timer1 can now be started by acquisition.c.
     */

    return 1;
}


// ============================================
// STOP ADC ACQUISITION
// ============================================

void adc_stop_capture(void)
{
    /*
     * Disable future automatic ADC triggers
     * and mark acquisition inactive.
     *
     * Write ADIF as zero so that an already pending
     * ADC interrupt flag is not accidentally cleared.
     */
    ATOMIC_BLOCK(ATOMIC_RESTORESTATE)
    {
        ADCSRA = (1 << ADEN)  |
                 (1 << ADIE)  |
                 (1 << ADPS2) |
                 (1 << ADPS1) |
                 (1 << ADPS0);

        adc_active = 0;
    }
}


// ============================================
// CAPTURE STATUS
// ============================================

uint8_t adc_capture_complete(void)
{
    return adc_complete_flag;
}


uint16_t adc_samples_captured(void)
{
    uint16_t count;

    /*
     * Read the 16-bit counter atomically.
     */
    ATOMIC_BLOCK(ATOMIC_RESTORESTATE)
    {
        count = adc_captured_samples;
    }

    return count;
}


// ============================================
// ADC CONVERSION-COMPLETE INTERRUPT
// ============================================

ISR(ADC_vect)
{
    /*
     * Clear the Timer1 Compare-B trigger flag
     * as early as possible.
     *
     * This allows the next Compare-B event
     * to produce a new rising edge.
     */
    TIFR1 = (1 << OCF1B);


    /*
     * Read ADC result.
     *
     * ADCL must be read first.
     */
    uint8_t low_byte = ADCL;
    uint8_t high_byte = ADCH;


    /*
     * Combine into a 10-bit result stored
     * inside a 16-bit variable.
     */
    uint16_t adc_result =
        ((uint16_t)high_byte << 8) | low_byte;


    /*
     * Ignore the result if acquisition has
     * been stopped.
     */
    if (!adc_active)
    {
        return;
    }


    /*
     * Store the converted sample.
     */
    if (!sample_buffer_store(adc_result))
    {
        /*
         * Defensive protection:
         * Stop auto-triggering if storage is full.
         */
        ADCSRA &= ~(1 << ADATE);

        adc_active = 0;

        adc_complete_flag = 1;

        return;
    }


    /*
     * Update captured sample count.
     */
    adc_captured_samples++;


    /*
     * Check whether the requested sample
     * count has been reached.
     */
    if (adc_captured_samples >= adc_target_samples)
    {
        /*
         * Disable future ADC auto-triggering.
         */
        ADCSRA &= ~(1 << ADATE);

        adc_active = 0;

        adc_complete_flag = 1;
    }
}