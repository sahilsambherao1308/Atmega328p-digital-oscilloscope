/*
 *  Bare-Metal Digital Oscilloscope
 * Module: adc.h
 * Target: ATmega328P
 *
 * Description:
 * ADC driver interface.
 */

#ifndef ADC_H
#define ADC_H

#include <stdint.h>


/*
 * Initialise ADC peripheral.
 *
 * Configures:
 * - ADC0 input
 * - AVCC reference
 * - 10-bit conversion
 * - ADC prescaler
 * - Timer1 Compare B auto-trigger source
 * - ADC completion interrupt
 */
void adc_init(void);


/*
 * Prepare and arm a new acquisition.
 *
 * sample_count = Number of samples requested.
 *
 * Returns:
 * 1 = Successfully armed.
 * 0 = Invalid request or capture already running.
 *
 * Timer1 must be stopped when this function is called.
 */
uint8_t adc_start_capture(uint16_t sample_count);


/*
 * Stop ADC auto-triggering.
 */
void adc_stop_capture(void);


/*
 * Check whether the requested capture is complete.
 *
 * Returns:
 * 1 = Complete.
 * 0 = Still acquiring.
 */
uint8_t adc_capture_complete(void);


/*
 * Get the number of samples captured.
 */
uint16_t adc_samples_captured(void);

#endif