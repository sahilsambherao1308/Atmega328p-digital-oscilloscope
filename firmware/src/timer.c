
/*
 * Module: timer.c
 * Target: ATmega328P
 * CPU Clock: 16 MHz (configured through Makefile)
 *
 * Description:
 * Timer1 CTC mode implementation.
 *
 * OCR1A determines the sampling period.
 * OCR1B determines the ADC trigger position.
 *
 * Timer1 Compare Match B is used as the ADC
 * auto-trigger source.
 */

#include <avr/io.h>
#include <stdint.h>

#include "project_config.h"
#include "timer.h"


// ============================================
// TIMER CONFIGURATION
// ============================================

#define TIMER1_MAX_COUNTS 65536UL

#define TIMER1_WGM_BITS (1 << WGM12)

#define TIMER1_CS_MASK ((1 << CS12) | \
                        (1 << CS11) | \
                        (1 << CS10))


// ============================================
// ADC TIMING CONSTRAINT
// ============================================

/*
 * ADC auto-triggered conversion:
 *
 * 13.5 ADC clock cycles.
 *
 * ADC clock = F_CPU / ADC_PRESCALER.
 *
 * Expressed as CPU clock cycles:
 *
 * 13.5 * ADC_PRESCALER
 *
 * Add 3 CPU cycles for trigger synchronization.
 */

#define ADC_CONVERSION_CPU_CYCLES \
    (((27UL * ADC_PRESCALER) / 2UL) + 3UL)


/*
 * Initial safety allowance for:
 * - ADC interrupt execution
 * - Reading ADC result
 * - Storing the sample
 * - Clearing OCF1B
 *
 * This is an engineering guard, not a guaranteed
 * execution-time measurement.
 */

#define ADC_ISR_GUARD_CYCLES 128UL

#define TIMER1_MIN_PERIOD_CPU_CYCLES \
    (ADC_CONVERSION_CPU_CYCLES + ADC_ISR_GUARD_CYCLES)


// ============================================
// PRESCALER TABLE
// ============================================

typedef struct
{
    uint16_t division_factor;

    uint8_t clock_select_bits;

} timer1_prescaler_t;


/*
 * Available Timer1 prescalers:
 *
 * CS12:CS11:CS10
 *
 * 001 = 1
 * 010 = 8
 * 011 = 64
 * 100 = 256
 * 101 = 1024
 */

static const timer1_prescaler_t timer1_prescalers[] =
{
    {1,    (1 << CS10)},

    {8,    (1 << CS11)},

    {64,   (1 << CS11) | (1 << CS10)},

    {256,  (1 << CS12)},

    {1024, (1 << CS12) | (1 << CS10)}
};


#define TIMER1_PRESCALER_COUNT \
    (sizeof(timer1_prescalers) / sizeof(timer1_prescalers[0]))


// ============================================
// TIMER INTERNAL STATE
// ============================================

static uint8_t timer1_clock_bits = 0;          // Stores the clock-select bits needed to start Timer1

static uint8_t timer1_configured = 0;          // Indicates whether a valid timer configuration exists

static uint16_t timer1_selected_prescaler = 0; // Stores the selected division factor

static uint32_t timer1_period_cycles = 0;      // Stores the timer period in CPU clock cycles


// ============================================
// TIMER INITIALIZATION
// ============================================

void timer1_init(void)
{
    /*
     * Stop Timer1.
     *
     * Disable timer clock selection.
     */
    TCCR1A = 0;

    TCCR1B = TIMER1_WGM_BITS;

    /*
     * Disable Timer1 CPU interrupts.
     *
     * We use hardware Compare-B triggering
     * for the ADC instead.
     */
    TIMSK1 = 0;

    /*
     * Reset timer counter.
     */
    TCNT1 = 0;

    /*
     * Clear pending Timer1 flags.
     *
     * Timer flags are write-one-to-clear.
     */
    TIFR1 = (1 << OCF1A) |
            (1 << OCF1B) |
            (1 << TOV1);

    timer1_clock_bits = 0;

    timer1_selected_prescaler = 0;

    timer1_period_cycles = 0;

    timer1_configured = 0;
}


// ============================================
// CONFIGURE SAMPLING PERIOD
// ============================================

timer1_status_t timer1_configure_sampling( uint16_t sample_count, uint32_t scan_duration_us)
{
    uint64_t numerator;                 // Stores the numerator of the timer tick calculation

    uint8_t configuration_found = 0;    // Indicates whether a suitable prescaler was found

    uint32_t selected_ticks = 0;        // Stores the required timer counter ticks

    uint8_t selected_clock_bits = 0;    // Stores the register bits for the selected prescaler

    uint16_t selected_division = 0;     // Stores the selected prescaler value


    /*
     * Stop any previous sampling timer configuration.
     *
     * Invalidate the previous configuration before
     * validating the new request.
     */
    timer1_stop();

    timer1_configured = 0;


    // ========================================
    // INPUT VALIDATION
    // ========================================

    if (sample_count == 0 ||
        sample_count > ADC_BUFFER_SIZE ||
        scan_duration_us == 0)
    {
        return TIMER1_STATUS_INVALID_ARGUMENT;
    }


    // ========================================
    // CALCULATE TIMER INPUT
    // ========================================

    /*
     * Required timer ticks:
     *
     * Ticks =
     * (F_CPU * scan_duration_us)
     * ------------------------------------
     * (1,000,000 * sample_count * prescaler)
     *
     * Use 64-bit arithmetic to avoid overflow.
     */
    numerator =
        (uint64_t)F_CPU * scan_duration_us;


    // ========================================
    // AUTOMATIC PRESCALER SELECTION
    // ========================================

    for (uint8_t i = 0; i < TIMER1_PRESCALER_COUNT; i++)
    {
        uint16_t division =
            timer1_prescalers[i].division_factor;

        uint64_t denominator =
            1000000ULL * sample_count * division;


        /*
         * Calculate rounded timer tick count.
         */
        uint64_t ticks =
            (numerator + (denominator / 2ULL)) /
            denominator;


        /*
         * Too few timer ticks.
         *
         * Increasing the prescaler will not help.
         */
        if (ticks < 3ULL)
        {
            return TIMER1_STATUS_RATE_TOO_HIGH;
        }


        /*
         * Timer1 has a 16-bit counter.
         *
         * If this configuration exceeds its range,
         * try the next larger prescaler.
         */
        if (ticks > TIMER1_MAX_COUNTS)
        {
            continue;
        }


        /*
         * Calculate actual timer period
         * in CPU clock cycles.
         */
        uint32_t period_cycles =
            (uint32_t)(ticks * division);


        /*
         * Validate ADC conversion and ISR timing.
         */
        if (period_cycles < TIMER1_MIN_PERIOD_CPU_CYCLES)
        {
            return TIMER1_STATUS_RATE_TOO_HIGH;
        }


        /*
         * Valid configuration found.
         */
        selected_ticks = (uint32_t)ticks;

        selected_clock_bits =
            timer1_prescalers[i].clock_select_bits;

        selected_division = division;

        configuration_found = 1;

        break;
    }


    /*
     * No available prescaler could represent
     * the requested sampling period.
     */
    if (!configuration_found)
    {
        return TIMER1_STATUS_PERIOD_TOO_LONG;
    }


    // ========================================
    // CONFIGURE TIMER1 REGISTERS
    // ========================================

    /*
     * Configure Timer1 in CTC mode.
     *
     * WGM13:0 = 0100
     *
     * OCR1A is TOP.
     *
     * CS12:0 = 000
     *
     * Timer remains stopped.
     */
    TCCR1A = 0;

    TCCR1B = TIMER1_WGM_BITS;


    /*
     * Set Timer1 TOP value.
     *
     * Timer counts from 0 to OCR1A.
     *
     * Total counts = OCR1A + 1.
     */
    OCR1A = (uint16_t)(selected_ticks - 1UL);


    /*
     * Place ADC trigger approximately halfway
     * through each Timer1 period.
     *
     * Ensure OCR1B remains below OCR1A.
     */
    OCR1B = (uint16_t)(selected_ticks / 2UL);


    /*
     * Reset Timer1 counter.
     */
    TCNT1 = 0;


    /*
     * Clear pending timer flags.
     */
    TIFR1 = (1 << OCF1A) |
            (1 << OCF1B) |
            (1 << TOV1);


    // ========================================
    // SAVE CONFIGURATION
    // ========================================

    timer1_clock_bits = selected_clock_bits;

    timer1_selected_prescaler = selected_division;

    timer1_period_cycles =
        selected_ticks * selected_division;

    timer1_configured = 1;


    return TIMER1_STATUS_OK;
}


// ============================================
// START TIMER1
// ============================================

void timer1_start(void)
{
    /*
     * Do not start Timer1 if configuration
     * has not been completed successfully.
     */
    if (!timer1_configured)
    {
        return;
    }


    /*
     * Reset counter before starting acquisition.
     */
    TCNT1 = 0;


    /*
     * Clear pending Compare-B flag.
     */
    TIFR1 = (1 << OCF1B);


    /*
     * Start Timer1.
     *
     * WGM12 = CTC mode.
     *
     * Clock selection bits determine
     * the automatically selected prescaler.
     */
    TCCR1B = TIMER1_WGM_BITS | timer1_clock_bits;
}


// ============================================
// STOP TIMER1
// ============================================

void timer1_stop(void)
{
    /*
     * Clear CS12, CS11 and CS10.
     *
     * This disconnects the timer clock
     * and stops the counter.
     *
     * Existing waveform-generation configuration
     * is preserved.
     */
    TCCR1B &= ~TIMER1_CS_MASK;
}


// ============================================
// TIMER STATUS
// ============================================

uint8_t timer1_is_running(void)
{
    return ((TCCR1B & TIMER1_CS_MASK) != 0);
}


// ============================================
// TIMER CONFIGURATION INFORMATION
// ============================================

uint32_t timer1_get_period_cpu_cycles(void)
{
    return timer1_period_cycles;
}


uint16_t timer1_get_prescaler(void)
{
    return timer1_selected_prescaler;
}
