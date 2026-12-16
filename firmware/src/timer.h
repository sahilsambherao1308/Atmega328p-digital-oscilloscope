/*
 * Module: timer.h
 * Target: ATmega328P
 *
 * Description:
 * Timer1 configuration and sampling control interface.
 */

#ifndef TIMER_H
#define TIMER_H

#include <stdint.h>


/*
 * Timer configuration results.
 */
typedef enum
{
    TIMER1_STATUS_OK = 0,

    TIMER1_STATUS_INVALID_ARGUMENT,

    TIMER1_STATUS_RATE_TOO_HIGH,

    TIMER1_STATUS_PERIOD_TOO_LONG

} timer1_status_t;


/*
 * Initialize Timer1.
 *
 * Timer remains stopped after initialization.
 */
void timer1_init(void);


/*
 * Configure Timer1 for the requested acquisition.
 *
 * sample_count:
 * Number of samples requested.
 *
 * scan_duration_us:
 * Requested acquisition window in microseconds.
 *
 * Returns a status code indicating whether
 * the requested sampling configuration is supported.
 */
timer1_status_t timer1_configure_sampling(
    uint16_t sample_count,
    uint32_t scan_duration_us
);


/*
 * Start Timer1.
 *
 * ADC must already be armed before this is called.
 */
void timer1_start(void);


/*
 * Stop Timer1.
 */
void timer1_stop(void);


/*
 * Check whether Timer1 is running.
 */
uint8_t timer1_is_running(void);


/*
 * Return the actual programmed sampling period
 * expressed in CPU clock cycles.
 */
uint32_t timer1_get_period_cpu_cycles(void);


/*
 * Return the selected Timer1 prescaler.
 */
uint16_t timer1_get_prescaler(void);

#endif