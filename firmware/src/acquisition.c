/*
 * Module: acquisition.c
 * Target: ATmega328P
 *
 * Description:
 * Coordinates Timer1, ADC and sample buffering.
 */

#include <stdint.h>

#include "project_config.h"

#include "acquisition.h"
#include "timer.h"
#include "adc.h"


// ============================================
// ACQUISITION INTERNAL STATE
// ============================================

static acquisition_state_t acquisition_state =
    ACQUISITION_IDLE;

static uint16_t requested_sample_count = 0;


// ============================================
// INITIALIZE ACQUISITION SYSTEM
// ============================================

void acquisition_init(void)
{
    /*
     * Initialize Timer1 first.
     *
     * It remains stopped.
     */
    timer1_init();


    /*
     * Initialize ADC.
     *
     * Performs one-time ADC warm-up conversion.
     */
    adc_init();


    /*
     * Initial acquisition state.
     */
    acquisition_state = ACQUISITION_IDLE;

    requested_sample_count = 0;
}


// ============================================
// START ACQUISITION
// ============================================

acquisition_status_t acquisition_start( uint16_t sample_count, uint32_t scan_duration_us)
{
    timer1_status_t timer_status;


    /*
     * Reject overlapping acquisitions.
     */
    if (acquisition_state == ACQUISITION_RUNNING)
    {
        return ACQUISITION_STATUS_BUSY;
    }


    /*
     * Validate sample count.
     */
    if (sample_count == 0 ||
        sample_count > ADC_BUFFER_SIZE ||
        scan_duration_us == 0)
    {
        return ACQUISITION_STATUS_INVALID_CONFIGURATION;
    }


    // ========================================
    // STEP 1: CONFIGURE TIMER1
    // ========================================

    /*
     * Calculate:
     *
     * Prescaler
     * OCR1A
     * OCR1B
     *
     * Timer remains stopped after configuration.
     */
    timer_status = timer1_configure_sampling( sample_count, scan_duration_us );


    if (timer_status != TIMER1_STATUS_OK)
    {
        return ACQUISITION_STATUS_TIMER_ERROR;
    }


    // ========================================
    // STEP 2: ARM ADC
    // ========================================

    /*
     * Prepare ADC for hardware triggering.
     *
     * The initial priming conversion happens here.
     * Timer1 is still stopped.
     */
    if (!adc_start_capture(sample_count))
    {
        timer1_stop();

        return ACQUISITION_STATUS_ADC_ERROR;
    }


    // ========================================
    // STEP 3: UPDATE ACQUISITION STATE
    // ========================================

    requested_sample_count = sample_count;

    acquisition_state = ACQUISITION_RUNNING;


    // ========================================
    // STEP 4: START TIMER1
    // ========================================

    /*
     * ADC is now armed.
     *
     * Starting Timer1 generates periodic
     * Compare-B events that trigger ADC conversions.
     */
    timer1_start();


    return ACQUISITION_STATUS_OK;
}


// ============================================
// PROCESS ACQUISITION
// ============================================

void acquisition_process(void)
{
    /*
     * Only inspect completion while acquiring.
     */
    if (acquisition_state != ACQUISITION_RUNNING)
    {
        return;
    }


    /*
     * Check whether the requested number of
     * ADC samples has been collected.
     */
    if (adc_capture_complete())
    {
        /*
         * Stop the timer first.
         *
         * This prevents further Compare-B events.
         */
        timer1_stop();


        /*
         * Disable ADC auto-triggering.
         */
        adc_stop_capture();


        /*
         * Mark the acquisition as complete.
         */
        acquisition_state = ACQUISITION_COMPLETE;
    }
}


// ============================================
// STOP ACQUISITION      // manual way to stop the acquisition
// ============================================

void acquisition_stop(void)
{
    /*
     * Stop Timer1 before disabling ADC triggering.
     */
    timer1_stop();

    /*
     * Disable ADC auto-triggering.
     */
    adc_stop_capture();


    /*
     * Return to idle state.
     */
    acquisition_state = ACQUISITION_IDLE;

    requested_sample_count = 0;
}


// ============================================
// ACQUISITION STATUS
// ============================================

acquisition_state_t acquisition_get_state(void)
{
    return acquisition_state;
}


// ============================================
// SAMPLE COUNT INFORMATION
// ============================================

uint16_t acquisition_get_sample_count(void)
{
    return adc_samples_captured();
}


uint16_t acquisition_get_requested_samples(void)
{
    return requested_sample_count;
}