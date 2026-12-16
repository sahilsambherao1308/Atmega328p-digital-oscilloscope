/*
 * Module: acquisition.h
 * Target: ATmega328P
 *
 * Description:
 * Acquisition controller interface.
 */

#ifndef ACQUISITION_H
#define ACQUISITION_H

#include <stdint.h>


// ============================================
// ACQUISITION STATES
// ============================================

typedef enum
{
    ACQUISITION_IDLE = 0,

    ACQUISITION_RUNNING,

    ACQUISITION_COMPLETE

} acquisition_state_t;


// ============================================
// ACQUISITION STATUS CODES
// ============================================

typedef enum
{
    ACQUISITION_STATUS_OK = 0,                    // Acquisition successfully started

    ACQUISITION_STATUS_BUSY,                      // Another acquisition is already running

    ACQUISITION_STATUS_INVALID_CONFIGURATION,     // Invalid sample count or duration

    ACQUISITION_STATUS_TIMER_ERROR,               // Timer configuration failed

    ACQUISITION_STATUS_ADC_ERROR                  // ADC could not be armed

} acquisition_status_t;


// ============================================
// FUNCTION DECLARATIONS
// ============================================

/*
 * Initialize Timer1 and ADC modules.
 */
void acquisition_init(void);


/*
 * Start a new acquisition.
 *
 * sample_count:
 * Number of ADC samples.
 *
 * scan_duration_us:
 * Total acquisition window in microseconds.
 */
acquisition_status_t acquisition_start( uint16_t sample_count, uint32_t scan_duration_us );


/*
 * Periodically call this function from main().
 *
 * Detects acquisition completion and stops Timer1.
 */
void acquisition_process(void);


/*
 * Stop the current acquisition.
 */
void acquisition_stop(void);


/*
 * Get current acquisition state.
 */
acquisition_state_t acquisition_get_state(void);


/*
 * Get number of samples acquired.
 */
uint16_t acquisition_get_sample_count(void);


/*
 * Get requested number of samples.
 */
uint16_t acquisition_get_requested_samples(void);


#endif