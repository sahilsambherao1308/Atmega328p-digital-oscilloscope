/*
 * Module: packet.h
 * Target: ATmega328P
 *
 * Description:
 * Binary packet transmission interface.
 */

#ifndef PACKET_H
#define PACKET_H

#include <stdint.h>


// ============================================
// PACKET STATUS
// ============================================

typedef enum
{
    PACKET_STATUS_OK = 0,

    PACKET_STATUS_NO_SAMPLES,

    PACKET_STATUS_INVALID_INTERVAL,

    PACKET_STATUS_BUFFER_READ_ERROR

} packet_status_t;


// ============================================
// PACKET TRANSMISSION
// ============================================

/*
 * Construct and transmit one binary capture packet.
 *
 * sequence_number:
 * Identifies the acquisition packet.
 *
 * Sample count is obtained from the ADC buffer.
 *
 * Sampling interval is obtained from Timer1's
 * actual programmed period.
 */
packet_status_t packet_send_capture(
    uint16_t sequence_number
);

#endif