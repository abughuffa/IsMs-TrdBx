package com.example.smsgateway.ui.help

import android.content.Context
import com.example.smsgateway.R

/**
 * Copy for the Help screen. Written for a non-technical operator
 * who has just installed the app and needs to know:
 *   • what this app does
 *   • how to expose the phone as an SMS gateway
 *   • how to configure the server to talk to it
 *   • what to do when messages don't arrive
 */
object HelpContent {

    // The text lives in res/values/help.xml, with its translations in res/values-xx/help.xml.
    fun intro(context: Context): String = context.getString(R.string.help_intro)

    fun footer(context: Context, versionName: String): String =
        context.getString(R.string.help_footer, versionName)

    fun sections(context: Context): List<HelpSection> = listOf(
        R.string.help_1_title to R.string.help_1_body,
        R.string.help_2_title to R.string.help_2_body,
        R.string.help_3_title to R.string.help_3_body,
        R.string.help_4_title to R.string.help_4_body,
        R.string.help_5_title to R.string.help_5_body,
        R.string.help_6_title to R.string.help_6_body,
        R.string.help_7_title to R.string.help_7_body
    ).map { (title, body) -> HelpSection(title = context.getString(title), body = context.getString(body)) }
}
